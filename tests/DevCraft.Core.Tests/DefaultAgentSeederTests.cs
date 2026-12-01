using DevCraft.Core.Automation;
using DevCraft.Core.Domain;

namespace DevCraft.Core.Tests;

public class DefaultAgentSeederTests
{
    private static (AgentSystem System, AgentSystemModel Sonnet) AddClaude(DevCraft.Core.Data.DevCraftDbContext db)
    {
        var system = new AgentSystem { Name = "Claude Code", Executable = "claude" };
        var fable = new AgentSystemModel { Name = "fable", Value = "fable", AgentSystem = system };
        var sonnet = new AgentSystemModel { Name = "sonnet", Value = "sonnet", AgentSystem = system };
        db.AgentSystems.Add(system);
        db.AgentSystemModels.AddRange(fable, sonnet);
        db.AgentThinkingLevels.Add(new AgentThinkingLevel { Name = "medium", Value = "medium", AgentSystem = system });
        db.SaveChanges();
        return (system, sonnet);
    }

    [Fact]
    public void Seed_EmptyDatabase_CreatesWorkflowAndReviewAgentsWithPrompts()
    {
        using var directory = new TestDirectory();
        using var db = directory.CreateContext();
        var (system, _) = AddClaude(db);

        var created = DefaultAgentSeeder.Seed(db, new BuiltInAgentChoice("Claude Code", "sonnet", "medium"));

        Assert.Equal(9, created);
        var statuses = db.Agents.Select(a => a.Status).ToList();
        Assert.Equal(
            [FeatureStatus.Discovery, FeatureStatus.Clarification, FeatureStatus.Research, FeatureStatus.Planning,
             FeatureStatus.Analysis, FeatureStatus.Implementation, FeatureStatus.Blocked],
            statuses.OrderBy(s => s).ToList());
        Assert.All(db.Agents, a =>
        {
            Assert.Equal(system.Id, a.SystemId);
            Assert.Null(a.ProjectId);
            Assert.False(a.Gated);
            Assert.True(a.PersonaPrompt.Length > 200);
        });
        Assert.Equal(2, db.ReviewAgents.Count());
        Assert.All(db.ReviewAgents, r => Assert.True(r.PersonaPrompt.Length > 200));
        Assert.Contains("TDD", db.Agents.Single(a => a.Status == FeatureStatus.Implementation).PersonaPrompt);
    }

    [Fact]
    public void Seed_UsesWorkItemInitModel_ElseSonnet()
    {
        using var directory = new TestDirectory();
        using var db = directory.CreateContext();
        AddClaude(db);

        DefaultAgentSeeder.Seed(db, null);

        Assert.All(db.Agents.Select(a => a.Model.Value).ToList(), v => Assert.Equal("sonnet", v));
    }

    [Fact]
    public void Seed_AgentsAlreadyExist_DoesNothing()
    {
        using var directory = new TestDirectory();
        using var db = directory.CreateContext();
        var (system, sonnet) = AddClaude(db);
        db.Agents.Add(new Agent { Name = "Mine", System = system, Model = sonnet, Status = FeatureStatus.Research });
        db.SaveChanges();

        Assert.Equal(0, DefaultAgentSeeder.Seed(db, null));
        Assert.Single(db.Agents);
    }

    [Fact]
    public void Seed_NoAgentSystem_DoesNothing()
    {
        using var directory = new TestDirectory();
        using var db = directory.CreateContext();

        Assert.Equal(0, DefaultAgentSeeder.Seed(db, null));
    }

    [Fact]
    public void StepPrompt_UsesAgentPromptAsInstructions()
    {
        var options = new AutomationOptions { ApiToken = "t" };
        var feature = new Feature { Name = "F", Status = FeatureStatus.Research };
        var agent = new Agent { Name = "R", PersonaPrompt = "CUSTOM RESEARCH INSTRUCTIONS", Status = FeatureStatus.Research };

        var prompt = new AgentPromptBuilder(options).BuildStep(feature, agent, new AgentRun(), "/r", null);

        Assert.Contains("CUSTOM RESEARCH INSTRUCTIONS", prompt);
        Assert.DoesNotContain(AgentPromptBuilder.StepInstructions(FeatureStatus.Research), prompt);
        Assert.Contains("/api/runs/", prompt);
    }

    [Fact]
    public void ReviewPrompt_UsesAgentPromptAndKeepsProtocol()
    {
        var options = new AutomationOptions { ApiToken = "t" };
        var feature = new Feature { Name = "F", Status = FeatureStatus.Approval, PullRequestUrl = "https://github.com/o/r/pull/1" };
        var reviewer = new ReviewAgent { Name = "Perf", PersonaPrompt = "CHECK ONLY PERFORMANCE" };

        var prompt = new AgentPromptBuilder(options).BuildReview(feature, reviewer, new AgentRun(), "/r");

        Assert.Contains("CHECK ONLY PERFORMANCE", prompt);
        Assert.Contains("Do not push, merge, approve or comment on GitHub", prompt);
    }
}
