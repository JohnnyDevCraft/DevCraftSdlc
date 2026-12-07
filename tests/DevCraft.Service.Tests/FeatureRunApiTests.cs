using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using DevCraft.Core.Domain;

namespace DevCraft.Service.Tests;

/// <summary>
/// Run on the board and on feature detail (WI-4 R3.4, R3.9, R4.1): a Feature with no working copy can be Run, and
/// feature detail follows the board's rule.
/// </summary>
[Collection("Service")]
public class FeatureRunApiTests : IClassFixture<ServiceFactory>
{
    private readonly ServiceFactory _factory;

    public FeatureRunApiTests(ServiceFactory factory)
    {
        _factory = factory;
        _factory.CreateClient().Dispose();
    }

    private sealed record Seeded(Guid FeatureId, string? GroupName);

    /// <summary>A Feature in Research with its own Project and an agent for Research (gated or not), optionally with a copy.</summary>
    private Seeded Seed(
        AutomationLevel automation,
        bool agentGated = false,
        bool withCopy = false,
        FeatureStatus status = FeatureStatus.Research,
        bool withAgent = true,
        Action<Feature>? arrange = null,
        string? initPlan = null)
    {
        return _factory.WithDb(db =>
        {
            var suffix = Guid.NewGuid().ToString("N")[..6];
            var project = new Project { Name = "Run" + suffix, RemoteRepoUrl = "https://example.test/r" };
            var item = new WorkItem
            {
                Name = "Item",
                Number = Random.Shared.Next(100_000, 900_000),
                Status = WorkItemStatus.InProgress,
                AutomationLevel = automation,
                InitPlan = initPlan,
            };
            var feature = new Feature { Name = "F", Status = status, Project = project, WorkItem = item };
            string? groupName = null;
            if (withCopy)
            {
                var group = new RepoGroup { Name = "G" + suffix, Path = "/tmp/devcraft-run-" + suffix };
                feature.Repo = new Repo { Project = project, RepoGroup = group, FolderName = "r" };
                feature.Branch = "feature/x";
                groupName = group.Name;
            }

            arrange?.Invoke(feature);
            db.Features.Add(feature);
            if (withAgent)
            {
                var system = new AgentSystem { Name = "Sys" + suffix, Executable = "claude" };
                var model = new AgentSystemModel { Name = "opus", Value = "opus", AgentSystem = system };
                db.Agents.Add(new Agent { Name = "Agent" + suffix, System = system, Model = model, Status = status, Gated = agentGated, Project = project });
            }

            db.SaveChanges();
            return new Seeded(feature.Id, groupName);
        });
    }

    private async Task<JsonNode> BoardCard(Guid featureId)
    {
        var board = await _factory.Authorized().GetFromJsonAsync<JsonObject>("/api/board");
        return board!["columns"]!.AsArray().SelectMany(c => c!["cards"]!.AsArray()).Single(c => c!["id"]!.GetValue<Guid>() == featureId)!;
    }

    private async Task<JsonObject> Detail(Guid featureId) =>
        (await _factory.Authorized().GetFromJsonAsync<JsonObject>($"/api/features/{featureId}"))!;

    private Guid OpenRun(AgentRunKind kind, Guid? featureId, FeatureStatus? status) => _factory.WithDb(db =>
    {
        var run = new AgentRun { Kind = kind, FeatureId = featureId, Status = status };
        db.AgentRuns.Add(run);
        db.SaveChanges();
        return run.Id;
    });

    private async Task<HttpResponseMessage> Block(Guid runId) =>
        await _factory.Authorized().PostAsJsonAsync($"/api/runs/{runId}/block", new { comment = "Question key: x\nwhat now?" });

    /// <summary>WI-133 R1.7, TASK-009: a review run cannot block its Feature, so Approval never moves to Blocked.</summary>
    [Fact]
    public async Task Block_FromReviewRun_IsRejected_ApprovalUnchanged()
    {
        var seeded = Seed(AutomationLevel.Full, status: FeatureStatus.Approval, withCopy: true);
        var runId = OpenRun(AgentRunKind.Review, seeded.FeatureId, FeatureStatus.Approval);

        var response = await Block(runId);

        Assert.False(response.IsSuccessStatusCode);
        Assert.Contains("not valid for a Review run", await response.Content.ReadAsStringAsync());
        Assert.Equal(FeatureStatus.Approval, _factory.WithDb(db => db.Features.Single(f => f.Id == seeded.FeatureId).Status));
        Assert.False(_factory.WithDb(db => db.AgentRuns.Single(r => r.Id == runId).Reported));
    }

    /// <summary>WI-133 R4.4 (guard): a run without a Feature never reaches the Feature block; its fail path is unchanged.</summary>
    [Fact]
    public async Task Block_RunWithoutFeatureId_IsRejected_FailPathUnchanged()
    {
        var item = _factory.WithDb(db =>
        {
            var workItem = new WorkItem { Name = "Init", Number = Random.Shared.Next(100_000, 900_000), Status = WorkItemStatus.Ready };
            db.WorkItems.Add(workItem);
            db.SaveChanges();
            return workItem.Id;
        });
        var runId = _factory.WithDb(db =>
        {
            var run = new AgentRun { Kind = AgentRunKind.WorkInit, WorkItemId = item };
            db.AgentRuns.Add(run);
            db.SaveChanges();
            return run.Id;
        });

        var blocked = await Block(runId);
        var failed = await _factory.Authorized().PostAsJsonAsync($"/api/runs/{runId}/fail", new { reason = "tracker unreadable" });

        Assert.False(blocked.IsSuccessStatusCode);
        Assert.Contains("No Feature run with that ID.", await blocked.Content.ReadAsStringAsync());
        Assert.True(failed.IsSuccessStatusCode);
        Assert.Contains("tracker unreadable", _factory.WithDb(db => db.WorkItems.Single(w => w.Id == item).LastError));
    }

    [Fact]
    public async Task Board_NoneWithoutCopy_OffersRun()
    {
        var seeded = Seed(AutomationLevel.None);

        Assert.True((await BoardCard(seeded.FeatureId))["waitingForOperator"]!.GetValue<bool>());
    }

    [Fact]
    public async Task Run_NoneWithoutCopy_SetsRunRequested()
    {
        var seeded = Seed(AutomationLevel.None);

        var response = await _factory.Authorized().PostAsync($"/api/features/{seeded.FeatureId}/run", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(_factory.WithDb(db => db.Features.Single(f => f.Id == seeded.FeatureId).RunRequested));
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public async Task Board_GatedWithoutCopy_FollowsTheGatedAgent(bool agentGated, bool expected)
    {
        var seeded = Seed(AutomationLevel.Gated, agentGated);

        Assert.Equal(expected, (await BoardCard(seeded.FeatureId))["waitingForOperator"]!.GetValue<bool>());
    }

    [Fact]
    public async Task Board_FullWithoutCopy_DoesNotOfferRun()
    {
        var seeded = Seed(AutomationLevel.Full);

        Assert.False((await BoardCard(seeded.FeatureId))["waitingForOperator"]!.GetValue<bool>());
    }

    [Fact]
    public async Task Board_NoneBlocked_DoesNotOfferRun()
    {
        var seeded = Seed(AutomationLevel.None, status: FeatureStatus.Blocked);

        Assert.False((await BoardCard(seeded.FeatureId))["waitingForOperator"]!.GetValue<bool>());
    }

    [Fact]
    public async Task Board_ActiveFeature_DoesNotOfferRun()
    {
        var seeded = Seed(AutomationLevel.None, arrange: f => f.IsActive = true);

        Assert.False((await BoardCard(seeded.FeatureId))["waitingForOperator"]!.GetValue<bool>());
    }

    [Fact]
    public async Task Board_RunAlreadyRequested_DoesNotOfferRunAgain()
    {
        var seeded = Seed(AutomationLevel.None, arrange: f => f.RunRequested = true);

        Assert.False((await BoardCard(seeded.FeatureId))["waitingForOperator"]!.GetValue<bool>());
    }

    [Fact]
    public async Task Board_NoReport_IdleNoneWithoutCopy_IsNotWaitingForCopy()
    {
        var seeded = Seed(AutomationLevel.None);

        Assert.False((await BoardCard(seeded.FeatureId))["waitingForCopy"]!.GetValue<bool>());
    }

    [Fact]
    public async Task Board_NoReport_RunRequestedWithoutCopy_IsWaitingForCopy()
    {
        var seeded = Seed(AutomationLevel.None, arrange: f => f.RunRequested = true);

        Assert.True((await BoardCard(seeded.FeatureId))["waitingForCopy"]!.GetValue<bool>());
    }

    [Fact]
    public async Task Detail_WaitingForRepoGroup_OnlyWithoutRepoAndWithPlan()
    {
        var waiting = Seed(AutomationLevel.None, initPlan: "{\"features\":[]}");
        var idle = Seed(AutomationLevel.None);

        Assert.True((await Detail(waiting.FeatureId))["waitingForRepoGroup"]!.GetValue<bool>());
        Assert.False((await Detail(idle.FeatureId))["waitingForRepoGroup"]!.GetValue<bool>());
    }

    [Fact]
    public async Task Detail_Assigned_CarriesBranchAndRepoGroup()
    {
        var seeded = Seed(AutomationLevel.None, withCopy: true);

        var card = (await Detail(seeded.FeatureId))["card"]!;

        Assert.Equal("feature/x", card["branch"]!.GetValue<string>());
        Assert.Equal(seeded.GroupName, card["repoGroup"]!.GetValue<string>());
    }

    [Fact]
    public async Task Detail_WaitingForOperator_MatchesTheBoard()
    {
        var seeded = Seed(AutomationLevel.None);

        var detail = (await Detail(seeded.FeatureId))["card"]!["waitingForOperator"]!.GetValue<bool>();

        Assert.True(detail);
        Assert.Equal((await BoardCard(seeded.FeatureId))["waitingForOperator"]!.GetValue<bool>(), detail);
    }

    [Fact]
    public async Task Detail_IdleNoneWithoutCopy_IsNotWaitingForCopy()
    {
        var seeded = Seed(AutomationLevel.None);

        Assert.False((await Detail(seeded.FeatureId))["card"]!["waitingForCopy"]!.GetValue<bool>());
    }
}
