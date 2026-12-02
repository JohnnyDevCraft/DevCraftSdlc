using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using DevCraft.Core.Domain;
using DevCraft.Core.Tests;

namespace DevCraft.Service.Tests;

/// <summary>Reset preview, Reset Repository and Retry cleanup over HTTP, against real Git (Spec D, Req 15-20).</summary>
[Collection("Service")]
public class RepoResetApiTests : IClassFixture<ServiceFactory>, IDisposable
{
    private readonly ServiceFactory _factory;
    private readonly GitSandbox _sandbox = new();

    public RepoResetApiTests(ServiceFactory factory)
    {
        _factory = factory;
        _factory.CreateClient().Dispose();
    }

    public void Dispose() => _sandbox.Dispose();

    private sealed record Copy(Guid RepoId, string Path, string Remote, Guid ProjectId);

    private Copy SeedCopy(Action<string>? arrange = null)
    {
        var remote = _sandbox.CreateRemote("r" + Guid.NewGuid().ToString("N")[..6]);
        var folder = "copy-" + Guid.NewGuid().ToString("N")[..6];
        var path = _sandbox.Clone(remote, folder);
        arrange?.Invoke(path);
        return _factory.WithDb(db =>
        {
            var project = new Project { Name = "Reset" + folder, RemoteRepoUrl = remote };
            var group = new RepoGroup { Name = "G" + folder, Path = _sandbox.Root };
            var repo = new Repo { Project = project, RepoGroup = group, FolderName = folder };
            db.Repos.Add(repo);
            db.SaveChanges();
            return new Copy(repo.Id, path, remote, project.Id);
        });
    }

    private Guid SeedFeature(Copy copy, bool withOpenRun, string? branch = null) => _factory.WithDb(db =>
    {
        var item = new WorkItem { Name = "Item", Number = Random.Shared.Next(100_000, 900_000), Status = WorkItemStatus.InProgress, AutomationLevel = AutomationLevel.None };
        var feature = new Feature { Name = "Reset me", Status = FeatureStatus.Implementation, ProjectId = copy.ProjectId, WorkItem = item, RepoId = copy.RepoId, Branch = branch };
        db.Features.Add(feature);
        if (withOpenRun)
        {
            feature.IsActive = true;
            db.AgentRuns.Add(new AgentRun { Kind = AgentRunKind.StepAgent, Feature = feature, Status = FeatureStatus.Implementation });
        }

        db.SaveChanges();
        return feature.Id;
    });

    [Fact]
    public async Task ResetPreview_ReturnsStateHoldersBlockers()
    {
        var copy = SeedCopy(path =>
        {
            _sandbox.Must(path, "checkout", "-b", "john/feature/wi-1");
            File.WriteAllText(Path.Combine(path, "README.md"), "changed\n");
        });
        SeedFeature(copy, withOpenRun: true, branch: "john/feature/wi-1");

        var response = await _factory.Authorized().GetAsync($"/api/repos/{copy.RepoId}/reset-preview");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = (await response.Content.ReadFromJsonAsync<JsonObject>())!;
        Assert.Equal(copy.Path, body["path"]!.GetValue<string>());
        Assert.Equal("john/feature/wi-1", body["branch"]!.GetValue<string>());
        Assert.Equal("main", body["baseBranch"]!.GetValue<string>());
        Assert.Equal(1, body["dirtyCount"]!.GetValue<int>());
        Assert.Equal("None", body["cleanupStatus"]!.GetValue<string>());
        var holder = body["holders"]!.AsArray().Single()!;
        Assert.Equal("Writes", holder["kind"]!.GetValue<string>());
        Assert.True(holder["isActive"]!.GetValue<bool>());
        Assert.Contains("Make safe and release", body["blockers"]!.AsArray().Single()!.GetValue<string>());
        Assert.NotEmpty(body["effects"]!.AsArray());
    }

    [Fact]
    public async Task ResetPreview_UnknownRepo_Returns404()
    {
        var response = await _factory.Authorized().GetAsync($"/api/repos/{Guid.NewGuid()}/reset-preview");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Reset_CleanCopy_EndsOnBaseSyncedWithUpstream()
    {
        var copy = SeedCopy(path => _sandbox.Must(path, "checkout", "-b", "john/feature/wi-2"));
        var remoteHead = _sandbox.AdvanceRemote(copy.Remote);

        var response = await _factory.Authorized().PostAsJsonAsync($"/api/repos/{copy.RepoId}/reset", new { confirmed = true });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("main", _sandbox.Branch(copy.Path));
        Assert.Equal(remoteHead, _sandbox.Head(copy.Path));
        Assert.Equal(_sandbox.Upstream(copy.Path), _sandbox.Head(copy.Path));
        Assert.Equal(RepoCleanupStatus.None, _factory.WithDb(db => db.Repos.Single(r => r.Id == copy.RepoId).CleanupStatus));
    }

    [Fact]
    public async Task Reset_Diverged_Returns409AndMarksFailed()
    {
        var copy = SeedCopy();
        _sandbox.AdvanceRemote(copy.Remote);
        // A local commit on main the remote does not have: the reset must refuse to call it synced, and keep it.
        _sandbox.Must(copy.Path, "commit", "--allow-empty", "-m", "Local only");
        var local = _sandbox.Head(copy.Path);

        var response = await _factory.Authorized().PostAsJsonAsync($"/api/repos/{copy.RepoId}/reset", new { confirmed = true });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var body = (await response.Content.ReadFromJsonAsync<JsonObject>())!;
        Assert.Contains("not on its upstream", body["error"]!.GetValue<string>());
        Assert.Equal(local, _sandbox.Head(copy.Path));
        Assert.Equal(RepoCleanupStatus.Failed, _factory.WithDb(db => db.Repos.Single(r => r.Id == copy.RepoId).CleanupStatus));
    }

    [Fact]
    public async Task Reset_WithoutConfirmed_Returns409Warning()
    {
        var copy = SeedCopy();
        SeedFeature(copy, withOpenRun: false);

        var response = await _factory.Authorized().PostAsJsonAsync($"/api/repos/{copy.RepoId}/reset", new { confirmed = false });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var body = (await response.Content.ReadFromJsonAsync<JsonObject>())!;
        Assert.Contains("Reset me", body["warning"]!.GetValue<string>());
        Assert.Equal(copy.RepoId, _factory.WithDb(db => db.Features.Single(f => f.RepoId == copy.RepoId).RepoId));
    }

    [Fact]
    public async Task Retry_AfterFix_Clears()
    {
        var copy = SeedCopy();
        _sandbox.Must(copy.Path, "commit", "--allow-empty", "-m", "Local only");
        var client = _factory.Authorized();
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync($"/api/repos/{copy.RepoId}/reset", new { confirmed = true })).StatusCode);
        _sandbox.Must(copy.Path, "push", "origin", "main");

        var response = await client.PostAsync($"/api/repos/{copy.RepoId}/cleanup/retry", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(RepoCleanupStatus.None, _factory.WithDb(db => db.Repos.Single(r => r.Id == copy.RepoId).CleanupStatus));
    }

    [Fact]
    public async Task Reset_ActiveRun_StopsRunAndBlocksFeature()
    {
        var copy = SeedCopy();
        var featureId = SeedFeature(copy, withOpenRun: true);
        var client = _factory.Authorized();

        var response = await client.PostAsJsonAsync($"/api/repos/{copy.RepoId}/reset", new { confirmed = true });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var run = _factory.WithDb(db => db.AgentRuns.Single(r => r.FeatureId == featureId));
        Assert.NotNull(run.EndedAt);
        Assert.Equal(AgentRunOutcome.Canceled, run.Outcome);
        var detail = (await client.GetFromJsonAsync<JsonObject>($"/api/features/{featureId}"))!;
        Assert.Equal("Blocked", detail["card"]!["status"]!.GetValue<string>());
        Assert.Null(detail["card"]!["workingCopy"]);
    }

    [Fact]
    public async Task Reset_ConfirmedWithStaleHolders_Returns409WarningAndKeepsHolder()
    {
        var copy = SeedCopy();
        var featureId = SeedFeature(copy, withOpenRun: false);

        // The preview the operator confirmed listed no holders.
        var response = await _factory.Authorized().PostAsJsonAsync($"/api/repos/{copy.RepoId}/reset", new { confirmed = true, expectedFeatureIds = Array.Empty<Guid>() });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var body = (await response.Content.ReadFromJsonAsync<JsonObject>())!;
        Assert.Contains("changed since the preview", body["warning"]!.GetValue<string>());
        Assert.Contains("Reset me", body["warning"]!.GetValue<string>());
        Assert.Equal(copy.RepoId, _factory.WithDb(db => db.Features.Single(f => f.Id == featureId).RepoId));
    }

    [Fact]
    public async Task Reset_ConfirmedWithMatchingHolders_Resets()
    {
        var copy = SeedCopy();
        var featureId = SeedFeature(copy, withOpenRun: false);

        var response = await _factory.Authorized().PostAsJsonAsync($"/api/repos/{copy.RepoId}/reset", new { confirmed = true, expectedFeatureIds = new[] { featureId } });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Null(_factory.WithDb(db => db.Features.Single(f => f.Id == featureId).RepoId));
    }

    [Fact]
    public async Task Retry_Recovered_WritesCleanupLineToServiceLog()
    {
        var copy = SeedCopy();
        _sandbox.Must(copy.Path, "commit", "--allow-empty", "-m", "Local only");
        var client = _factory.Authorized();
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync($"/api/repos/{copy.RepoId}/reset", new { confirmed = true })).StatusCode);
        _sandbox.Must(copy.Path, "push", "origin", "main");

        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync($"/api/repos/{copy.RepoId}/cleanup/retry", null)).StatusCode);

        var failed = await client.GetFromJsonAsync<JsonObject>("/api/service-log?level=Warning&contains=" + Uri.EscapeDataString(copy.Path + " could not return"));
        Assert.True(failed!["total"]!.GetValue<int>() >= 1);
        var recovered = await client.GetFromJsonAsync<JsonObject>("/api/service-log?contains=" + Uri.EscapeDataString(copy.Path + " is back on its base branch"));
        Assert.True(recovered!["total"]!.GetValue<int>() >= 1);
    }
}
