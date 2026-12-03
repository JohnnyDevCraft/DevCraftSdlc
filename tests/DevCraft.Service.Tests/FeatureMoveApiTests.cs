using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using DevCraft.Core.Domain;

namespace DevCraft.Service.Tests;

/// <summary>Manual Implementation moves and the gated Approval → Complete over HTTP (Spec F, Req 23-26; D9, D18).</summary>
[Collection("Service")]
public class FeatureMoveApiTests : IClassFixture<ScriptedShellServiceFactory>
{
    private readonly ScriptedShellServiceFactory _factory;

    public FeatureMoveApiTests(ScriptedShellServiceFactory factory)
    {
        _factory = factory;
        _factory.CreateClient().Dispose();
    }

    private sealed record Seeded(Guid FeatureId, Guid WorkItemId, Guid? RunId, Guid RepoId);

    private Seeded Seed(FeatureStatus status, AgentRunKind? openRun = null, string? pullRequestUrl = null, bool runRequested = false) => _factory.WithDb(db =>
    {
        var suffix = Guid.NewGuid().ToString("N")[..6];
        var project = new Project { Name = "Move" + suffix, RemoteRepoUrl = "https://example.test/m" };
        var item = new WorkItem { Name = "Move item", Number = Random.Shared.Next(100_000, 900_000), Status = WorkItemStatus.InProgress, AutomationLevel = AutomationLevel.None };
        var repo = new Repo { Project = project, RepoGroup = new RepoGroup { Name = "G" + suffix, Path = "/tmp/devcraft-move-" + suffix }, FolderName = "m" };
        var feature = new Feature
        {
            Name = "Move me", Status = status, Project = project, WorkItem = item, Repo = repo, PullRequestUrl = pullRequestUrl, RunRequested = runRequested,
            Branch = "john/feature/move",
        };
        db.Features.Add(feature);
        AgentRun? run = null;
        if (openRun is AgentRunKind kind)
        {
            run = new AgentRun { Kind = kind, Feature = feature, Status = status, WorkingDirectory = kind == AgentRunKind.Review ? "/tmp/devcraft-move-" + suffix + "/m" : null };
            feature.IsActive = kind != AgentRunKind.Review;
            db.AgentRuns.Add(run);
        }

        db.SaveChanges();
        return new Seeded(feature.Id, item.Id, run?.Id, repo.Id);
    });

    private Task<HttpResponseMessage> Move(Guid id, string target, bool confirmed) =>
        _factory.Authorized().PostAsJsonAsync($"/api/features/{id}/move", new { target, confirmed });

    private T Read<T>(Func<DevCraft.Core.Data.DevCraftDbContext, T> read) => _factory.WithDb(read);

    [Fact]
    public async Task Move_Unconfirmed_Returns409Warning_NoChange()
    {
        var seeded = Seed(FeatureStatus.Implementation, AgentRunKind.StepAgent);

        var response = await Move(seeded.FeatureId, "Approval", confirmed: false);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var body = (await response.Content.ReadFromJsonAsync<JsonObject>())!;
        Assert.Contains("agent is running", body["warning"]!.GetValue<string>());
        Assert.Equal(FeatureStatus.Implementation, Read(db => db.Features.Single(f => f.Id == seeded.FeatureId).Status));
        Assert.Null(Read(db => db.AgentRuns.Single(r => r.Id == seeded.RunId).EndedAt));
    }

    [Fact]
    public async Task Move_ToApproval_Confirmed_StopsRunClearsRequestPersists()
    {
        var seeded = Seed(FeatureStatus.Implementation, AgentRunKind.StepAgent, runRequested: true);

        var response = await Move(seeded.FeatureId, "Approval", confirmed: true);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var run = Read(db => db.AgentRuns.Single(r => r.Id == seeded.RunId));
        Assert.Equal(AgentRunOutcome.Canceled, run.Outcome);
        var detail = (await _factory.Authorized().GetFromJsonAsync<JsonObject>($"/api/features/{seeded.FeatureId}"))!;
        Assert.Equal("Approval", detail["card"]!["status"]!.GetValue<string>());
        Assert.False(detail["card"]!["runRequested"]!.GetValue<bool>());
        Assert.False(detail["card"]!["isActive"]!.GetValue<bool>());
        Assert.Equal(WorkItemStatus.InProgress, Read(db => db.WorkItems.Single(w => w.Id == seeded.WorkItemId).Status));
    }

    [Fact]
    public async Task Move_ToComplete_Confirmed_CompletesAndMarksCleanup()
    {
        var seeded = Seed(FeatureStatus.Implementation, AgentRunKind.StepAgent, pullRequestUrl: "https://github.com/o/r/pull/3");

        var response = await Move(seeded.FeatureId, "Complete", confirmed: true);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(FeatureStatus.Complete, Read(db => db.Features.Single(f => f.Id == seeded.FeatureId).Status));
        Assert.Equal(RepoCleanupStatus.Pending, Read(db => db.Repos.Single(r => r.Id == seeded.RepoId).CleanupStatus));
        Assert.Equal(WorkItemStatus.Complete, Read(db => db.WorkItems.Single(w => w.Id == seeded.WorkItemId).Status));
        Assert.Equal(AgentRunOutcome.Canceled, Read(db => db.AgentRuns.Single(r => r.Id == seeded.RunId).Outcome));
    }

    [Fact]
    public async Task Move_ThenLateRunReport_Returns409AndStatusHolds()
    {
        var seeded = Seed(FeatureStatus.Implementation, AgentRunKind.StepAgent);
        await Move(seeded.FeatureId, "Approval", confirmed: true);

        var late = await _factory.Authorized().PostAsJsonAsync($"/api/runs/{seeded.RunId}/complete-implementation",
            new { prTitle = "[X] - Late", prDescription = "Late", branch = "late/branch" });

        Assert.Equal(HttpStatusCode.Conflict, late.StatusCode);
        var feature = Read(db => db.Features.Single(f => f.Id == seeded.FeatureId));
        Assert.Equal(FeatureStatus.Approval, feature.Status);
        Assert.Equal("john/feature/move", feature.Branch);
        Assert.False(Read(db => db.FeatureDocs.Any(d => d.FeatureId == seeded.FeatureId && d.Type == FileType.PRDossier)));
    }

    [Fact]
    public async Task Move_FeatureLeftImplementationBeforeGate_FailsWithoutStoppingRuns()
    {
        var seeded = Seed(FeatureStatus.Planning, AgentRunKind.StepAgent);

        var response = await Move(seeded.FeatureId, "Approval", confirmed: true);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.NotNull((await response.Content.ReadFromJsonAsync<JsonObject>())!["error"]);
        Assert.Null(Read(db => db.AgentRuns.Single(r => r.Id == seeded.RunId).EndedAt));
        Assert.Equal(FeatureStatus.Planning, Read(db => db.Features.Single(f => f.Id == seeded.FeatureId).Status));
    }

    [Fact]
    public async Task Move_BadTarget_Returns409Error()
    {
        var seeded = Seed(FeatureStatus.Implementation, AgentRunKind.StepAgent);

        var response = await Move(seeded.FeatureId, "Planning", confirmed: true);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.NotNull((await response.Content.ReadFromJsonAsync<JsonObject>())!["error"]);
        Assert.Null(Read(db => db.AgentRuns.Single(r => r.Id == seeded.RunId).EndedAt));
    }

    [Fact]
    public async Task Complete_MergedUnconfirmed_StopsRunsInsideGate()
    {
        _factory.Shell.PullRequestState = "MERGED";
        var seeded = Seed(FeatureStatus.Approval, AgentRunKind.Review, pullRequestUrl: "https://github.com/o/r/pull/4");

        var response = await _factory.Authorized().PostAsJsonAsync($"/api/features/{seeded.FeatureId}/complete", new { confirmed = false });

        _factory.Shell.PullRequestState = "OPEN";
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(AgentRunOutcome.Canceled, Read(db => db.AgentRuns.Single(r => r.Id == seeded.RunId).Outcome));
        Assert.Equal(FeatureStatus.Complete, Read(db => db.Features.Single(f => f.Id == seeded.FeatureId).Status));
        Assert.Equal(RepoCleanupStatus.Pending, Read(db => db.Repos.Single(r => r.Id == seeded.RepoId).CleanupStatus));
    }

    [Fact]
    public async Task Complete_FromApproval_StopsReviewRunAndMarksCleanup()
    {
        var seeded = Seed(FeatureStatus.Approval, AgentRunKind.Review, pullRequestUrl: "https://github.com/o/r/pull/5");

        var response = await _factory.Authorized().PostAsJsonAsync($"/api/features/{seeded.FeatureId}/complete", new { confirmed = true });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(AgentRunOutcome.Canceled, Read(db => db.AgentRuns.Single(r => r.Id == seeded.RunId).Outcome));
        Assert.Equal(RepoCleanupStatus.Pending, Read(db => db.Repos.Single(r => r.Id == seeded.RepoId).CleanupStatus));
    }

    [Fact]
    public async Task Complete_Unmerged_StillWarns()
    {
        var seeded = Seed(FeatureStatus.Approval, AgentRunKind.Review, pullRequestUrl: "https://github.com/o/r/pull/6");

        var response = await _factory.Authorized().PostAsJsonAsync($"/api/features/{seeded.FeatureId}/complete", new { confirmed = false });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("The pull request is not merged. Complete anyway?", (await response.Content.ReadFromJsonAsync<JsonObject>())!["warning"]!.GetValue<string>());
        Assert.Null(Read(db => db.AgentRuns.Single(r => r.Id == seeded.RunId).EndedAt));
        Assert.Equal(FeatureStatus.Approval, Read(db => db.Features.Single(f => f.Id == seeded.FeatureId).Status));
    }
}
