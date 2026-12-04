using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using DevCraft.Core.Domain;
using DevCraft.Core.Tests;

namespace DevCraft.Service.Tests;

/// <summary>
/// Update from remote (Beta 12 R4.6, TASK-045 to TASK-047): a fast-forward of the copy's current branch inside the tick
/// gate, against real Git. Every refusal leaves HEAD, the branch, the local branch refs and the working tree as they were
/// (AN-17); only the remote-tracking refs may move from the fetch.
/// </summary>
[Collection("Service")]
public class RepoUpdateApiTests : IClassFixture<GatedGitServiceFactory>, IDisposable
{
    private readonly GatedGitServiceFactory _factory;
    private readonly GitSandbox _sandbox = new();

    public RepoUpdateApiTests(GatedGitServiceFactory factory)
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

    private sealed record Copy(Guid RepoId, string Path, string Remote, Guid ProjectId);

    /// <summary>What a refusal must not change (AN-17).</summary>
    private sealed record Snapshot(string Head, string Branch, string LocalRefs, string Porcelain);

    private Snapshot Take(string path) => new(
        _sandbox.Head(path),
        _sandbox.Branch(path),
        _sandbox.Must(path, "for-each-ref", "refs/heads", "--format=%(refname) %(objectname)"),
        _sandbox.Must(path, "status", "--porcelain"));

    private Copy SeedCopy(Action<string>? arrange = null, Action<Repo>? record = null)
    {
        var remote = _sandbox.CreateRemote("r" + Guid.NewGuid().ToString("N")[..6]);
        var folder = "copy-" + Guid.NewGuid().ToString("N")[..6];
        var path = _sandbox.Clone(remote, folder);
        arrange?.Invoke(path);
        return _factory.WithDb(db =>
        {
            var project = new Project { Name = "Update" + folder, RemoteRepoUrl = remote };
            var group = new RepoGroup { Name = "G" + folder, Path = _sandbox.Root };
            var repo = new Repo { Project = project, RepoGroup = group, FolderName = folder };
            record?.Invoke(repo);
            db.Repos.Add(repo);
            db.SaveChanges();
            return new Copy(repo.Id, path, remote, project.Id);
        });
    }

    private void SeedFeature(Copy copy, bool withOpenRun, string? branch = null) => _factory.WithDb(db =>
    {
        var item = new WorkItem { Name = "Item", Number = Random.Shared.Next(100_000, 900_000), Status = WorkItemStatus.InProgress, AutomationLevel = AutomationLevel.None };
        var feature = new Feature { Name = "Holder", Status = FeatureStatus.Implementation, ProjectId = copy.ProjectId, WorkItem = item, RepoId = copy.RepoId, Branch = branch };
        db.Features.Add(feature);
        if (withOpenRun)
        {
            feature.IsActive = true;
            db.AgentRuns.Add(new AgentRun { Kind = AgentRunKind.StepAgent, Feature = feature, Status = FeatureStatus.Implementation });
        }

        db.SaveChanges();
        return feature.Id;
    });

    private Task<HttpResponseMessage> Update(Guid repoId) => _factory.Authorized().PostAsync($"/api/repos/{repoId}/update", null);

    private async Task<string> RefusedWith(Copy copy)
    {
        var before = Take(copy.Path);

        var response = await Update(copy.RepoId);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(before, Take(copy.Path));
        var body = (await response.Content.ReadFromJsonAsync<JsonObject>())!;
        return body["error"]!.GetValue<string>();
    }

    [Fact]
    public async Task FastForwardsCleanCopy()
    {
        var copy = SeedCopy();
        var remoteHead = _sandbox.AdvanceRemote(copy.Remote);

        var response = await Update(copy.RepoId);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(remoteHead, _sandbox.Head(copy.Path));
        Assert.Equal("main", _sandbox.Branch(copy.Path));
        Assert.Empty(_sandbox.Must(copy.Path, "status", "--porcelain").Trim());
    }

    [Fact]
    public async Task AlreadyUpToDateIsSuccessWithNote()
    {
        var copy = SeedCopy();
        var before = Take(copy.Path);

        var response = await Update(copy.RepoId);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = (await response.Content.ReadFromJsonAsync<JsonObject>())!;
        Assert.Contains("Already up to date", body["warning"]!.GetValue<string>());
        Assert.Equal(before, Take(copy.Path));
    }

    [Fact]
    public async Task IdleHolderAllowed()
    {
        var copy = SeedCopy();
        SeedFeature(copy, withOpenRun: false, branch: "main");
        var remoteHead = _sandbox.AdvanceRemote(copy.Remote);

        var response = await Update(copy.RepoId);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(remoteHead, _sandbox.Head(copy.Path));
        Assert.Equal(copy.RepoId, _factory.WithDb(db => db.Features.Single(f => f.RepoId == copy.RepoId).RepoId));
    }

    [Fact]
    public async Task NeverSwitchesBranch()
    {
        var copy = SeedCopy(path =>
        {
            _sandbox.Must(path, "checkout", "-b", "john/feature/wi-7");
            _sandbox.Must(path, "push", "-u", "origin", "john/feature/wi-7");
        });
        var localMain = _sandbox.Must(copy.Path, "rev-parse", "refs/heads/main").Trim();
        _sandbox.AdvanceRemote(copy.Remote);
        var featureHead = _sandbox.AdvanceRemote(copy.Remote, "john/feature/wi-7");

        var response = await Update(copy.RepoId);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("john/feature/wi-7", _sandbox.Branch(copy.Path));
        Assert.Equal(featureHead, _sandbox.Head(copy.Path));
        Assert.Equal(localMain, _sandbox.Must(copy.Path, "rev-parse", "refs/heads/main").Trim());
    }

    [Fact]
    public async Task RunsInsideTickGate()
    {
        var copy = SeedCopy();
        var remoteHead = _sandbox.AdvanceRemote(copy.Remote);
        var client = _factory.Authorized();
        _factory.Git.Release.Reset();
        _factory.Git.Entered.Reset();
        _factory.Git.Armed = true;

        var update = client.PostAsync($"/api/repos/{copy.RepoId}/update", null);
        Assert.True(_factory.Git.Entered.Wait(TimeSpan.FromSeconds(20)));
        var tick = client.PostAsync("/api/loop/tick", null);
        var finishedEarly = await Task.WhenAny(tick, Task.Delay(750)) == tick;
        _factory.Git.Armed = false;
        _factory.Git.Release.Set();
        var response = await update;
        await tick;

        Assert.False(finishedEarly);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(remoteHead, _sandbox.Head(copy.Path));
    }

    [Fact]
    public async Task RefusesDirty()
    {
        var copy = SeedCopy(path => File.WriteAllText(Path.Combine(path, "README.md"), "local edit\n"));
        _sandbox.AdvanceRemote(copy.Remote);

        Assert.Contains("uncommitted changes", await RefusedWith(copy));
    }

    [Fact]
    public async Task RefusesDetached()
    {
        var copy = SeedCopy(path => _sandbox.Must(path, "checkout", "--detach"));
        _sandbox.AdvanceRemote(copy.Remote);

        Assert.Contains("detached", await RefusedWith(copy));
    }

    [Fact]
    public async Task RefusesNoUpstream()
    {
        var copy = SeedCopy(path => _sandbox.Must(path, "checkout", "-b", "local-only"));
        _sandbox.AdvanceRemote(copy.Remote);

        Assert.Contains("no upstream", await RefusedWith(copy));
    }

    [Fact]
    public async Task RefusesDiverged()
    {
        var copy = SeedCopy(path => _sandbox.Must(path, "commit", "--allow-empty", "-m", "Local only"));
        _sandbox.AdvanceRemote(copy.Remote);

        Assert.Contains("not on its upstream", await RefusedWith(copy));
    }

    [Fact]
    public async Task RefusesActiveRun()
    {
        var copy = SeedCopy();
        SeedFeature(copy, withOpenRun: true, branch: "main");
        _sandbox.AdvanceRemote(copy.Remote);

        Assert.Contains("running", await RefusedWith(copy));
    }

    [Fact]
    public async Task RefusesOpenReview()
    {
        var copy = SeedCopy();
        _factory.WithDb(db =>
        {
            // The reviewed Feature is not assigned to the copy: only the review run's working directory holds it (D16).
            var item = new WorkItem { Name = "Reviewed", Number = Random.Shared.Next(100_000, 900_000), Status = WorkItemStatus.InProgress, AutomationLevel = AutomationLevel.None };
            var feature = new Feature { Name = "Under review", Status = FeatureStatus.Approval, ProjectId = copy.ProjectId, WorkItem = item };
            db.AgentRuns.Add(new AgentRun { Kind = AgentRunKind.Review, Feature = feature, Status = FeatureStatus.Approval, WorkingDirectory = copy.Path });
            db.SaveChanges();
            return 0;
        });
        _sandbox.AdvanceRemote(copy.Remote);

        Assert.Contains("review", await RefusedWith(copy));
    }

    [Fact]
    public async Task RefusesActiveReferenceOnlyHolder()
    {
        var copy = SeedCopy();
        _factory.WithDb(db =>
        {
            // A Work Item writes another Project's copy in the same group (with a running agent) and reads this copy's
            // Project, so it holds this copy Reference Only and active.
            var readCopy = db.Repos.Single(r => r.Id == copy.RepoId);
            var other = new Project { Name = "Writer" + Guid.NewGuid().ToString("N")[..6] };
            var otherCopy = new Repo { Project = other, RepoGroupId = readCopy.RepoGroupId, FolderName = "writer-" + Guid.NewGuid().ToString("N")[..6] };
            var item = new WorkItem { Name = "Reads it", Number = Random.Shared.Next(100_000, 900_000), Status = WorkItemStatus.InProgress, AutomationLevel = AutomationLevel.None };
            item.Projects.Add(new WorkItemProject { ProjectId = copy.ProjectId, Writes = false });
            var feature = new Feature { Name = "Writer feature", Status = FeatureStatus.Implementation, Project = other, WorkItem = item, Repo = otherCopy, IsActive = true };
            db.Features.Add(feature);
            db.AgentRuns.Add(new AgentRun { Kind = AgentRunKind.StepAgent, Feature = feature, Status = FeatureStatus.Implementation });
            db.SaveChanges();
            return 0;
        });
        _sandbox.AdvanceRemote(copy.Remote);

        Assert.Contains("running", await RefusedWith(copy));
    }

    [Fact]
    public async Task RefusesMissing()
    {
        var copy = SeedCopy();
        Directory.Delete(copy.Path, recursive: true);

        var response = await Update(copy.RepoId);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var body = (await response.Content.ReadFromJsonAsync<JsonObject>())!;
        Assert.Contains("missing", body["error"]!.GetValue<string>());
        Assert.False(Directory.Exists(copy.Path));
    }

    [Fact]
    public async Task RefusesQuarantined()
    {
        var copy = SeedCopy(record: repo =>
        {
            repo.CleanupStatus = RepoCleanupStatus.Failed;
            repo.CleanupError = "main has no upstream branch.";
        });
        _sandbox.AdvanceRemote(copy.Remote);

        Assert.Contains("cleanup", await RefusedWith(copy));
        Assert.Equal(RepoCleanupStatus.Failed, _factory.WithDb(db => db.Repos.Single(r => r.Id == copy.RepoId).CleanupStatus));
    }

    [Fact]
    public async Task UnknownRepoIs404()
    {
        var response = await Update(Guid.NewGuid());

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
