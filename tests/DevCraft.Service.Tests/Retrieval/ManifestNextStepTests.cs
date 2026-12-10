using System.Text.Json.Nodes;
using DevCraft.Core.Domain;
using DevCraft.Service.Tests.Fixtures;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Service.Tests.Retrieval;

/// <summary>The manifest's automation and next-step context (WI-140 R3.1 to R3.3, Analysis A18): information only.</summary>
[Collection("Service")]
public class ManifestNextStepTests(ServiceFactory factory) : IClassFixture<ServiceFactory>
{
    private readonly ManifestReader _reader = new(factory.Authorized());

    private Task<JsonObject> ManifestAsync(Guid featureId) => _reader.GetAsync($"/api/features/{featureId}/context");

    private (Guid FeatureId, Guid ProjectId) Seed(FeatureStatus status, AutomationLevel automation = AutomationLevel.Gated)
    {
        var seeded = ManifestSeed.Full(factory, status: status);
        factory.WithDb(db => { db.WorkItems.Single(w => w.Id == seeded.WorkItemId).AutomationLevel = automation; return db.SaveChanges(); });
        return (seeded.FeatureId, seeded.ProjectId);
    }

    private Guid ProjectAgent(Guid projectId, FeatureStatus status, bool gated = false) => factory.WithDb(db =>
    {
        var template = db.Agents.Include(a => a.System).Include(a => a.Model).First(a => a.ProjectId == projectId);
        var agent = new Agent { Name = $"{status} agent", System = template.System, Model = template.Model, Status = status, Gated = gated, ProjectId = projectId };
        db.Agents.Add(agent);
        db.SaveChanges();
        return agent.Id;
    });

    [Fact]
    public async Task Manifest_IncludesAutomationLevel()
    {
        var (featureId, _) = Seed(FeatureStatus.Research, AutomationLevel.Full);

        var manifest = await ManifestAsync(featureId);

        Assert.Equal("Full", manifest["workItem"]!["automationLevel"]!.GetValue<string>());
    }

    [Fact]
    public async Task Manifest_NextStep_NamesResolvedAgentAndGate()
    {
        var (featureId, projectId) = Seed(FeatureStatus.Planning);
        var agentId = ProjectAgent(projectId, FeatureStatus.Analysis, gated: true);

        var next = (await ManifestAsync(featureId))["nextStep"]!;

        Assert.Equal("Analysis", next["stage"]!.GetValue<string>());
        Assert.Equal(agentId, next["agentId"]!.GetValue<Guid>());
        Assert.True(next["agentGated"]!.GetValue<bool>());
        Assert.True(next["agentAvailable"]!.GetValue<bool>());
        Assert.Equal("AwaitingRun", next["disposition"]!.GetValue<string>());
    }

    [Fact]
    public async Task Manifest_NextStep_NoAgent_AgentAvailableFalse()
    {
        var (featureId, _) = Seed(FeatureStatus.Discovery);

        var next = (await ManifestAsync(featureId))["nextStep"]!;

        Assert.Equal("Clarification", next["stage"]!.GetValue<string>());
        Assert.False(next["agentAvailable"]!.GetValue<bool>());
        Assert.Equal("NoAgent", next["disposition"]!.GetValue<string>());
    }

    [Fact]
    public async Task Manifest_NextStep_NoteStatesUncertainty()
    {
        var (featureId, _) = Seed(FeatureStatus.Research);

        var note = (await ManifestAsync(featureId))["nextStep"]!["note"]!.GetValue<string>();

        Assert.Contains("Informational only", note);
        Assert.Contains("decided at launch", note);
    }

    [Fact]
    public async Task Manifest_Implementation_AwaitingPullRequest_NullStage()
    {
        var (featureId, _) = Seed(FeatureStatus.Implementation);

        var next = (await ManifestAsync(featureId))["nextStep"]!;

        Assert.Null(next["stage"]);
        Assert.Equal("AwaitingPullRequest", next["disposition"]!.GetValue<string>());
    }

    [Fact]
    public async Task Manifest_Approval_AwaitingApproval_NullStage()
    {
        var (featureId, _) = Seed(FeatureStatus.Approval);

        var next = (await ManifestAsync(featureId))["nextStep"]!;

        Assert.Null(next["stage"]);
        Assert.Equal("AwaitingApproval", next["disposition"]!.GetValue<string>());
    }

    [Fact]
    public async Task Manifest_Blocked_NamesReturnStageAndAgent()
    {
        var (featureId, projectId) = Seed(FeatureStatus.Blocked, AutomationLevel.Full);
        var agentId = ProjectAgent(projectId, FeatureStatus.Research);
        factory.WithDb(db =>
        {
            db.FeatureLogs.Add(new FeatureLog { FeatureId = featureId, Type = LogType.Block, Status = FeatureStatus.Research, Content = "Which database?", LogDate = DateTime.UtcNow });
            return db.SaveChanges();
        });

        var next = (await ManifestAsync(featureId))["nextStep"]!;

        Assert.Equal("Research", next["stage"]!.GetValue<string>());
        Assert.Equal(agentId, next["agentId"]!.GetValue<Guid>());
        Assert.Equal("AutoContinue", next["disposition"]!.GetValue<string>());
    }
}
