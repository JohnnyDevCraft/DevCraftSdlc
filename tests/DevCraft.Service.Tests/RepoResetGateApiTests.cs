using System.Net;
using System.Net.Http.Json;
using DevCraft.Core.Domain;
using DevCraft.Core.Tests;

namespace DevCraft.Service.Tests;

/// <summary>Reset Repository holds the tick gate: the loop cannot allocate a copy while it is being reset (Req 16, D9).</summary>
[Collection("Service")]
public class RepoResetGateApiTests : IClassFixture<GatedGitServiceFactory>, IDisposable
{
    private readonly GatedGitServiceFactory _factory;
    private readonly GitSandbox _sandbox = new();

    public RepoResetGateApiTests(GatedGitServiceFactory factory)
    {
        _factory = factory;
        _factory.CreateClient().Dispose();
    }

    public void Dispose()
    {
        _factory.Git.Armed = false;
        _factory.Git.Release.Set();
        _sandbox.Dispose();
    }

    [Fact]
    public async Task Reset_WhileRunning_TickWaitsAndCannotAllocate()
    {
        var remote = _sandbox.CreateRemote();
        var path = _sandbox.Clone(remote, "gated");
        _sandbox.Must(path, "checkout", "-b", "john/feature/old");
        var (repoId, waitingId) = _factory.WithDb(db =>
        {
            var project = new Project { Name = "Gated" + Guid.NewGuid().ToString("N")[..6], RemoteRepoUrl = remote };
            var repo = new Repo { Project = project, RepoGroup = new RepoGroup { Name = "Gated", Path = _sandbox.Root }, FolderName = "gated" };
            var item = new WorkItem { Name = "Waiting", Number = 4242, Status = WorkItemStatus.InProgress, AutomationLevel = AutomationLevel.Full };
            item.Projects.Add(new WorkItemProject { Project = project, Writes = true });
            var waiting = new Feature { Name = "Waiting", Status = FeatureStatus.Discovery, Project = project, WorkItem = item };
            db.Repos.Add(repo);
            db.Features.Add(waiting);
            db.SaveChanges();
            return (repo.Id, waiting.Id);
        });
        var client = _factory.Authorized();
        _factory.Git.Armed = true;

        var reset = client.PostAsJsonAsync($"/api/repos/{repoId}/reset", new { confirmed = true });
        Assert.True(_factory.Git.Entered.Wait(TimeSpan.FromSeconds(20)));
        var tick = client.PostAsync("/api/loop/tick", null);
        var finishedEarly = await Task.WhenAny(tick, Task.Delay(750)) == tick;
        var allocatedMidReset = _factory.WithDb(db => db.Features.Single(f => f.Id == waitingId).RepoId);
        _factory.Git.Release.Set();
        var resetResponse = await reset;
        await tick;

        Assert.False(finishedEarly);
        Assert.Null(allocatedMidReset);
        Assert.Equal(HttpStatusCode.OK, resetResponse.StatusCode);
        Assert.Equal("main", _sandbox.Branch(path));
    }
}
