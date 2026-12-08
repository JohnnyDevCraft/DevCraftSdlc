using System.Net.Http.Json;
using System.Text.Json.Nodes;
using DevCraft.Core.Domain;
using DevCraft.Core.Workflow;

namespace DevCraft.Service.Tests;

/// <summary>WI-133 R5.7, TASK-031: the Board and detail say why a blocked Feature is not moving.</summary>
[Collection("Service")]
public class BlockedCardApiTests : IClassFixture<ServiceFactory>
{
    private readonly ServiceFactory _factory;

    public BlockedCardApiTests(ServiceFactory factory)
    {
        _factory = factory;
        _factory.CreateClient().Dispose();
    }

    /// <summary>A Feature blocked from Research at level None or Gated, so the service loop never starts anything.</summary>
    private Guid Blocked(string scenario) => _factory.WithDb(db =>
    {
        var suffix = Guid.NewGuid().ToString("N")[..6];
        var project = new Project { Name = "Blk" + suffix, RemoteRepoUrl = "https://example.test/r" };
        var item = new WorkItem { Name = "Item", Number = Random.Shared.Next(100_000, 900_000), Status = WorkItemStatus.InProgress, AutomationLevel = AutomationLevel.None };
        var group = new RepoGroup { Name = "G" + suffix, Path = "/tmp/devcraft-blk-" + suffix };
        var feature = new Feature
        {
            Name = "F", Status = FeatureStatus.Research, Project = project, WorkItem = item, Branch = "feature/x",
            Repo = new Repo { Project = project, RepoGroup = group, FolderName = "r" },
        };
        db.Features.Add(feature);
        if (scenario != "NoBlockedAgent")
        {
            var system = new AgentSystem { Name = "Sys" + suffix, Executable = "claude" };
            var model = new AgentSystemModel { Name = "opus", Value = "opus", AgentSystem = system };
            db.Agents.Add(new Agent { Name = "Blocked" + suffix, System = system, Model = model, Status = FeatureStatus.Blocked, Project = project, Gated = true });
        }

        db.SaveChanges();
        new FeatureWorkflow(db, Core.SystemClock.Instance).Block(feature.Id, LogAuthor.Operator, "stuck");
        switch (scenario)
        {
            case "GatedWaitingForRun":
                item.AutomationLevel = AutomationLevel.Gated;
                break;
            case "LimitReached":
                // Gated with a gated agent: at level None the limit never binds, so it is never the reason (PR #11 review nit 2).
                item.AutomationLevel = AutomationLevel.Gated;
                feature.ResolutionAttempts = 99;
                break;
            case "Quarantined":
                feature.Repo.CleanupStatus = RepoCleanupStatus.Failed;
                break;
            case "ResolverRunning":
                feature.IsActive = true;
                break;
            case "AwaitingOperator":
                db.AgentRuns.Add(new AgentRun { Kind = AgentRunKind.Blocked, FeatureId = feature.Id, StartedAt = DateTime.UtcNow.AddSeconds(1), EndedAt = DateTime.UtcNow.AddSeconds(2), Outcome = AgentRunOutcome.Failed });
                break;
        }

        db.SaveChanges();
        return feature.Id;
    });

    private async Task<JsonNode> BoardCard(Guid featureId)
    {
        var board = await _factory.Authorized().GetFromJsonAsync<JsonObject>("/api/board");
        return board!["columns"]!.AsArray().SelectMany(c => c!["cards"]!.AsArray()).Single(c => c!["id"]!.GetValue<Guid>() == featureId)!;
    }

    [Theory]
    [InlineData("WaitingForRun", "WaitingForRun")]
    [InlineData("GatedWaitingForRun", "WaitingForRun")]
    [InlineData("NoBlockedAgent", "NoBlockedAgent")]
    [InlineData("LimitReached", "LimitReached")]
    [InlineData("Quarantined", "Quarantined")]
    [InlineData("ResolverRunning", "ResolverRunning")]
    [InlineData("AwaitingOperator", "AwaitingOperator")]
    public async Task BlockedCard_Reason(string scenario, string reason)
    {
        var id = Blocked(scenario);

        Assert.Equal(reason, (await BoardCard(id))["blockedReason"]!.GetValue<string>());
        var detail = await _factory.Authorized().GetFromJsonAsync<JsonObject>($"/api/features/{id}");
        Assert.Equal(reason, detail!["card"]!["blockedReason"]!.GetValue<string>());
    }

    [Fact]
    public async Task BlockedAtLevelNone_WaitingForOperatorTrue()
    {
        var id = Blocked("WaitingForRun");

        Assert.True((await BoardCard(id))["waitingForOperator"]!.GetValue<bool>());
    }

    [Fact]
    public async Task BlockedQuarantined_NotWaitingForOperator_BecauseRunIsRefused()
    {
        var id = Blocked("Quarantined");

        Assert.False((await BoardCard(id))["waitingForOperator"]!.GetValue<bool>());
    }

    [Fact]
    public async Task OpenFeature_HasNoBlockedReason()
    {
        var id = Blocked("WaitingForRun");
        _factory.WithDb(db => new FeatureWorkflow(db, Core.SystemClock.Instance).Unblock(id, "answered"));

        Assert.Null((await BoardCard(id))["blockedReason"]);
    }

    /// <summary>WI-133 R5.5: Run on a blocked Feature whose copy is quarantined or missing is refused with a reason.</summary>
    [Theory]
    [InlineData("Quarantined", "quarantined")]
    [InlineData("NoCopy", "no working copy")]
    public async Task Run_BlockedFeature_CopyUnusable_RefusedWithReason_FlagNotSet(string scenario, string text)
    {
        var id = Blocked(scenario);
        if (scenario == "NoCopy")
        {
            _factory.WithDb(db =>
            {
                db.Features.Single(f => f.Id == id).RepoId = null;
                return db.SaveChanges();
            });
        }

        var response = await _factory.Authorized().PostAsync($"/api/features/{id}/run", null);

        Assert.False(response.IsSuccessStatusCode);
        Assert.Contains(text, await response.Content.ReadAsStringAsync());
        Assert.False(_factory.WithDb(db => db.Features.Single(f => f.Id == id).RunRequested));
    }
}
