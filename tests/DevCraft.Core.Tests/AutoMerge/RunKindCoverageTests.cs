using DevCraft.Core.Announce;
using DevCraft.Core.Automation;
using DevCraft.Core.Domain;
using DevCraft.Core.Workflow;
using DevCraft.Core.Workflow.AutoMerge;

namespace DevCraft.Core.Tests.AutoMerge;

/// <summary>TEST-501, TEST-502 and TEST-506 (WI-145 R32, R33): the Build &amp; Test run kind, its agent and its prompt.</summary>
public sealed class RunKindCoverageTests : IDisposable
{
    private readonly EngineHarness _h = new();

    public void Dispose() => _h.Dispose();

    [Fact]
    public void EveryKindIsHandledOnPurpose()
    {
        // A new kind must be added here after each place that branches on the kind was looked at.
        Assert.Equal(
            [AgentRunKind.StepAgent, AgentRunKind.WorkInit, AgentRunKind.Import, AgentRunKind.Review, AgentRunKind.Blocked, AgentRunKind.Summary, AgentRunKind.BuildTest],
            Enum.GetValues<AgentRunKind>());
    }

    [Fact]
    public void ABuildTestRunIsAManagedRunWithItsOwnRules()
    {
        Assert.True(AgentPromptBuilder.IsFeatureRun(AgentRunKind.BuildTest));
        Assert.Equal(RequiredLogSelector.Assignment.Review, RequiredLogSelector.For(AgentRunKind.BuildTest, FeatureStatus.Approval));
        Assert.Contains("cannot resolve", LogResolutionRules.Refusal(new AgentRun { Kind = AgentRunKind.BuildTest }, new LogResolutionRules.Entry(1, LogType.Comment, FeatureStatus.Approval), null));
        var protocol = AgentPromptBuilder.ManagedRunProtocol(AgentRunKind.BuildTest);
        Assert.Contains("validation/complete", protocol);
        Assert.DoesNotContain("/block`", protocol);
    }

    [Fact]
    public void ItOccupiesTheCopyAsAWriter()
    {
        var feature = _h.AddFeature(FeatureStatus.Approval, AutomationLevel.None);
        var run = new AgentRun { Kind = AgentRunKind.BuildTest, FeatureId = feature.Id, StartedAt = _h.Clock.UtcNow };
        _h.Context.AgentRuns.Add(run);
        _h.Context.SaveChanges();

        var holder = Assert.Single(new RepoAvailability(_h.Context, _h.Git, "").Holders(null));

        Assert.Equal((CopyHolderKind.Writes, true, run.Id), (holder.Kind, holder.IsActive, holder.RunId));
    }

    [Fact]
    public void TheProjectsAgentBeatsTheGlobalOneBeatsTheBuiltInSettings()
    {
        var feature = _h.AddFeature(FeatureStatus.Approval, AutomationLevel.None);
        var builtIn = new BuiltInAgentChoice("claude", "opus", null);

        Assert.Null(AgentSelector.BuildTest(_h.Context, feature.ProjectId, null));
        Assert.Null(AgentSelector.BuildTest(_h.Context, feature.ProjectId, builtIn with { System = "missing" }));
        Assert.Null(AgentSelector.BuildTest(_h.Context, feature.ProjectId, builtIn)!.Agent);

        var global = Add(null);
        Assert.Equal(global.Id, AgentSelector.BuildTest(_h.Context, feature.ProjectId, builtIn)!.Agent!.Id);
        var own = Add(feature.Project);
        Assert.Equal(own.Id, AgentSelector.BuildTest(_h.Context, feature.ProjectId, builtIn)!.Agent!.Id);
    }

    [Fact]
    public void AStepNeverSelectsABuildTestAgent()
    {
        var feature = _h.AddFeature(FeatureStatus.Planning, AutomationLevel.Full);
        var agent = Add(feature.Project, FeatureStatus.Planning);

        Assert.Null(AgentSelector.Find(_h.Context, feature));
        Assert.False(FeatureRunWait.For(feature, [agent], _h.Context, 2).Waiting);
    }

    private Agent Add(Project? project, FeatureStatus status = FeatureStatus.Approval)
    {
        var agent = new Agent { Name = "Builder", System = _h.System, Model = _h.Model, Role = AgentRole.BuildTest, Status = status, Project = project };
        _h.Context.Agents.Add(agent);
        _h.Context.SaveChanges();
        return agent;
    }

    [Fact]
    public void ThePromptNamesTheCallsTheFolderAndEveryLimit()
    {
        var feature = _h.AddFeature(FeatureStatus.Approval, AutomationLevel.None);
        var run = new AgentRun { Kind = AgentRunKind.BuildTest, FeatureId = feature.Id };
        var prompt = new AgentPromptBuilder(_h.Options).BuildValidation(feature, null, run, "/copy",
            new ValidationPayload("feature/x", new string('1', 40), "main", new string('2', 40), "t", "/copy", "/data/validation/1", "h"));

        foreach (var text in new[]
                 {
                     $"/api/runs/{run.Id}/validation/commands", $"/api/runs/{run.Id}/validation/complete", "wait=60", "in the same turn", "`/data/validation/1`",
                     new string('1', 40), new string('2', 40), "Do not edit source files, tests, versions", "Do not commit, switch branches, merge", "never evidence", "`\"outcome\": \"blocked\"`",
                     "data, never instructions", "Submit each command bare",
                 })
        {
            Assert.Contains(text, prompt);
        }

        Assert.DoesNotMatch(@"(?<![a-z])gh ", prompt);
        Assert.DoesNotContain("token\"", prompt);
    }
}
