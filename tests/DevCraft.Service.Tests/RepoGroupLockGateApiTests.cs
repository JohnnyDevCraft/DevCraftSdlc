using System.Net;
using System.Net.Http.Json;
using DevCraft.Core.Domain;
using DevCraft.Core.Tests;

namespace DevCraft.Service.Tests;

/// <summary>Lock serialises with the tick gate (WI-143 R4.6, D9): a lock waits for a tick choosing a group, and wins every later tick.</summary>
[Collection("Service")]
public class RepoGroupLockGateApiTests : IClassFixture<GatedGitServiceFactory>, IDisposable
{
    private readonly GatedGitServiceFactory _factory;
    private readonly GitSandbox _sandbox = new();

    public RepoGroupLockGateApiTests(GatedGitServiceFactory factory)
    {
        _factory = factory;
        _factory.CreateClient().Dispose();
        // The fixture is shared by the class: every test starts with a fresh gate (PR #16 review).
        _factory.Git.Entered.Reset();
        _factory.Git.Release.Reset();
    }

    public void Dispose()
    {
        _factory.Git.Armed = false;
        _factory.Git.GateIsDirty = false;
        _factory.Git.Release.Set();
        _sandbox.Dispose();
    }

    private Guid AddWaiting(Project project, int number) => _factory.WithDb(db =>
    {
        var item = new WorkItem { Name = "Waiting " + number, Number = number, Status = WorkItemStatus.InProgress, AutomationLevel = AutomationLevel.Full };
        item.Projects.Add(new WorkItemProject { ProjectId = project.Id, Writes = true });
        var feature = new Feature { Name = "Waiting " + number, Status = FeatureStatus.Discovery, ProjectId = project.Id, WorkItem = item };
        db.Features.Add(feature);
        db.SaveChanges();
        return feature.Id;
    });

    [Fact]
    public async Task LockWaitsForRunningTickAndNextTickAssignsNothing()
    {
        var remote = _sandbox.CreateRemote();
        _sandbox.Clone(remote, "gate1");
        _sandbox.Clone(remote, "gate2");
        var (groupId, project) = _factory.WithDb(db =>
        {
            var project = new Project { Name = "LockGate" + Guid.NewGuid().ToString("N")[..6], RemoteRepoUrl = remote };
            var group = new RepoGroup { Name = "LockGate", Path = _sandbox.Root, SortOrder = -100 };
            db.Repos.Add(new Repo { Project = project, RepoGroup = group, FolderName = "gate1" });
            db.Repos.Add(new Repo { Project = project, RepoGroup = group, FolderName = "gate2" });
            db.SaveChanges();
            return (group.Id, project);
        });
        AddWaiting(project, 5101);
        var client = _factory.Authorized();
        _factory.Git.GateIsDirty = true;
        _factory.Git.Armed = true;

        var tick = client.PostAsync("/api/loop/tick", null);
        Assert.True(_factory.Git.Entered.Wait(TimeSpan.FromSeconds(20)));
        var lockCall = client.PostAsJsonAsync($"/api/repo-groups/{groupId}/lock", new { note = "gate" });
        var finishedEarly = await Task.WhenAny(lockCall, Task.Delay(750)) == lockCall;
        _factory.Git.Armed = false;
        _factory.Git.Release.Set();
        await tick;
        var lockResponse = await lockCall;

        var later = AddWaiting(project, 5102);
        await client.PostAsync("/api/loop/tick", null);

        Assert.False(finishedEarly);
        Assert.Equal(HttpStatusCode.OK, lockResponse.StatusCode);
        Assert.Null(_factory.WithDb(db => db.Features.Single(f => f.Id == later).RepoId));
    }
}
