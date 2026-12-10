using DevCraft.Core.Automation;
using DevCraft.Core.Domain;
using DevCraft.Core.Workflow;

using Harness = DevCraft.Core.Tests.EngineHarness;

namespace DevCraft.Core.Tests.Workflow;

/// <summary>
/// The shared next-action evaluator (WI-140 R4): the scheduler's per-Feature rules stated once, read-only, for the
/// automation loop, the manifest and DevCraft Announce.
/// </summary>
public class NextActionEvaluatorTests
{
    private const int Limit = 2;

    private static NextActionResult For(Harness h, Feature feature, bool ignoreActiveRun = false) =>
        NextActionEvaluator.ForFeature(h.Context, feature, Limit, ignoreActiveRun);

    private static FeatureLog AddBlock(Harness h, Feature feature, DateTime at, string text = "Which database?")
    {
        var block = new FeatureLog { FeatureId = feature.Id, Type = LogType.Block, Status = FeatureStatus.Research, Content = text, LogDate = at };
        h.Context.FeatureLogs.Add(block);
        h.Context.SaveChanges();
        return block;
    }

    [Fact]
    public void ForFeature_FullAutomation_GatedNextAgent_WillStart()
    {
        using var h = new Harness();
        var agent = h.AddAgent(FeatureStatus.Planning, gated: true);
        var feature = h.AddFeature(FeatureStatus.Planning, AutomationLevel.Full);

        var result = For(h, feature);

        Assert.Equal(NextActionKind.WillStart, result.Kind);
        Assert.Equal(agent.Id, result.AgentId);
    }

    [Fact]
    public void ForFeature_Gated_UngatedNextAgent_WillStart()
    {
        using var h = new Harness();
        h.AddAgent(FeatureStatus.Planning);
        var feature = h.AddFeature(FeatureStatus.Planning, AutomationLevel.Gated);

        Assert.Equal(NextActionKind.WillStart, For(h, feature).Kind);
    }

    [Fact]
    public void ForFeature_Gated_GatedNextAgent_AwaitingRunGated()
    {
        using var h = new Harness();
        h.AddAgent(FeatureStatus.Analysis, gated: true);
        var feature = h.AddFeature(FeatureStatus.Analysis, AutomationLevel.Gated);

        var result = For(h, feature);

        Assert.Equal(NextActionKind.AwaitingRun, result.Kind);
        Assert.True(result.Gated);
        Assert.Equal(FeatureStatus.Analysis, result.Stage);
    }

    [Fact]
    public void ForFeature_NoneAutomation_AwaitingRun()
    {
        using var h = new Harness();
        h.AddAgent(FeatureStatus.Planning);
        var feature = h.AddFeature(FeatureStatus.Planning, AutomationLevel.None);

        var result = For(h, feature);

        Assert.Equal(NextActionKind.AwaitingRun, result.Kind);
        Assert.False(result.Gated);
    }

    [Fact]
    public void ForFeature_RunRequested_OverridesNoneAndQuarantine_WillStart()
    {
        using var h = new Harness();
        h.AddAgent(FeatureStatus.Planning);
        var feature = h.AddFeature(FeatureStatus.Planning, AutomationLevel.None);
        feature.RunRequested = true;
        feature.Repo!.CleanupStatus = RepoCleanupStatus.Failed;
        h.Context.SaveChanges();

        Assert.Equal(NextActionKind.WillStart, For(h, feature).Kind);
    }

    [Fact]
    public void ForFeature_ProjectAgentOverride_IsPreferredOverGlobal()
    {
        using var h = new Harness();
        h.AddAgent(FeatureStatus.Planning);
        var feature = h.AddFeature(FeatureStatus.Planning, AutomationLevel.Full);
        var own = h.AddAgent(FeatureStatus.Planning, project: h.Context.Projects.Single(p => p.Id == feature.ProjectId));

        var result = For(h, feature);

        Assert.Equal(own.Id, result.AgentId);
    }

    [Fact]
    public void ForFeature_NoAgentForStage_NoAgent()
    {
        using var h = new Harness();
        var feature = h.AddFeature(FeatureStatus.Planning, AutomationLevel.Full);

        var result = For(h, feature);

        Assert.Equal(NextActionKind.NoAgent, result.Kind);
        Assert.Equal(FeatureStatus.Planning, result.Stage);
    }

    [Fact]
    public void ForFeature_QuarantinedCopy_Quarantined()
    {
        using var h = new Harness();
        h.AddAgent(FeatureStatus.Planning);
        var feature = h.AddFeature(FeatureStatus.Planning, AutomationLevel.Full);
        feature.Repo!.CleanupStatus = RepoCleanupStatus.Failed;
        h.Context.SaveChanges();

        Assert.Equal(NextActionKind.Quarantined, For(h, feature).Kind);
    }

    [Fact]
    public void ForFeature_NoWorkingCopy_NoCopy()
    {
        using var h = new Harness();
        h.AddAgent(FeatureStatus.Planning);
        var feature = h.AddFeature(FeatureStatus.Planning, AutomationLevel.Full, withRepo: false);

        Assert.Equal(NextActionKind.NoCopy, For(h, feature).Kind);
    }

    [Fact]
    public void ForFeature_ImplementationPrPending_PullRequestPending()
    {
        using var h = new Harness();
        h.AddAgent(FeatureStatus.Implementation);
        var feature = h.AddFeature(FeatureStatus.Implementation, AutomationLevel.Full);
        h.Context.AgentRuns.Add(new AgentRun
        {
            Kind = AgentRunKind.StepAgent, FeatureId = feature.Id, Status = FeatureStatus.Implementation,
            Outcome = AgentRunOutcome.Completed, Reported = true, StartedAt = h.Clock.UtcNow,
        });
        h.Context.SaveChanges();

        Assert.Equal(NextActionKind.PullRequestPending, For(h, feature).Kind);
    }

    [Fact]
    public void ForFeature_BlockedByPrFailure_ReportsBlockedDisposition()
    {
        using var h = new Harness();
        h.AddAgent(FeatureStatus.Blocked);
        var feature = h.AddFeature(FeatureStatus.Blocked, AutomationLevel.Full);
        AddBlock(h, feature, h.Clock.UtcNow, PullRequestBlocks.CreationFailed + "gh: not logged in");

        var result = For(h, feature);

        Assert.Equal(NextActionKind.ResolverMayStart, result.Kind);
        Assert.True(result.BlockedByPullRequest);
    }

    [Fact]
    public void ForFeature_Approval_AwaitingApprovalWithReviewAgentsInNameOrder()
    {
        using var h = new Harness();
        var feature = h.AddFeature(FeatureStatus.Approval, AutomationLevel.Full);
        h.Context.ReviewAgents.Add(new ReviewAgent { Name = "Security", System = h.System, Model = h.Model, Active = true });
        h.Context.ReviewAgents.Add(new ReviewAgent { Name = "Code review", System = h.System, Model = h.Model, Active = true });
        h.Context.SaveChanges();

        var result = For(h, feature);

        Assert.Equal(NextActionKind.AwaitingApproval, result.Kind);
        Assert.Equal(["Code review", "Security"], result.ReviewAgents);
    }

    [Fact]
    public void ForFeature_Blocked_FirstAttempt_ResolverMayStart()
    {
        using var h = new Harness();
        h.AddAgent(FeatureStatus.Blocked);
        var feature = h.AddFeature(FeatureStatus.Blocked, AutomationLevel.Full);
        AddBlock(h, feature, h.Clock.UtcNow);

        var result = For(h, feature);

        Assert.Equal(NextActionKind.ResolverMayStart, result.Kind);
        Assert.False(result.BlockedByPullRequest);
    }

    [Fact]
    public void ForFeature_Blocked_ResolverAlreadyTriedForThisBlock_ResolverAlreadyTried()
    {
        using var h = new Harness();
        h.AddAgent(FeatureStatus.Blocked);
        var feature = h.AddFeature(FeatureStatus.Blocked, AutomationLevel.Full);
        var blockedAt = h.Clock.UtcNow;
        AddBlock(h, feature, blockedAt);
        h.Context.AgentRuns.Add(new AgentRun { Kind = AgentRunKind.Blocked, FeatureId = feature.Id, StartedAt = blockedAt.AddMinutes(1), EndedAt = blockedAt.AddMinutes(2), Outcome = AgentRunOutcome.Completed });
        h.Context.SaveChanges();

        Assert.Equal(NextActionKind.ResolverAlreadyTried, For(h, feature).Kind);
    }

    [Fact]
    public void ForFeature_Blocked_BudgetExhausted_LimitReachedNeedsEscalation()
    {
        using var h = new Harness();
        h.AddAgent(FeatureStatus.Blocked);
        var feature = h.AddFeature(FeatureStatus.Blocked, AutomationLevel.Full);
        feature.ResolutionAttempts = Limit;
        h.Context.SaveChanges();
        AddBlock(h, feature, h.Clock.UtcNow);

        var result = For(h, feature);

        Assert.Equal(NextActionKind.ResolverLimitReached, result.Kind);
        Assert.True(result.NeedsEscalation);
        Assert.Null(feature.ResolutionEscalatedAt);
        Assert.False(h.Context.ChangeTracker.HasChanges());
    }

    [Fact]
    public void ForFeature_Blocked_AlreadyEscalated_LimitReachedNoEscalation()
    {
        using var h = new Harness();
        h.AddAgent(FeatureStatus.Blocked);
        var feature = h.AddFeature(FeatureStatus.Blocked, AutomationLevel.Full);
        var blockedAt = h.Clock.UtcNow;
        AddBlock(h, feature, blockedAt);
        feature.ResolutionAttempts = Limit;
        feature.ResolutionEscalatedAt = blockedAt.AddMinutes(1);
        h.Context.SaveChanges();

        var result = For(h, feature);

        Assert.Equal(NextActionKind.ResolverLimitReached, result.Kind);
        Assert.False(result.NeedsEscalation);
    }

    [Theory]
    [InlineData(FeatureStatus.Complete)]
    [InlineData(FeatureStatus.Canceled)]
    public void ForFeature_CompleteOrCanceled_Closed(FeatureStatus status)
    {
        using var h = new Harness();
        var feature = h.AddFeature(status, AutomationLevel.Full);

        var result = For(h, feature);

        Assert.Equal(NextActionKind.Closed, result.Kind);
        Assert.Equal(status, result.ClosedStatus);
    }

    [Fact]
    public void ForFeature_IgnoreActiveRun_ReportsNextStageNotRunning()
    {
        using var h = new Harness();
        h.AddAgent(FeatureStatus.Planning);
        var feature = h.AddFeature(FeatureStatus.Planning, AutomationLevel.Full);
        feature.IsActive = true;
        h.Context.SaveChanges();

        Assert.Equal(NextActionKind.Running, For(h, feature).Kind);
        Assert.Equal(NextActionKind.WillStart, For(h, feature, ignoreActiveRun: true).Kind);
    }

    [Fact]
    public void ForStage_ChangedAutomationLevel_ChangesDisposition()
    {
        using var h = new Harness();
        h.AddAgent(FeatureStatus.Analysis, gated: true);
        var feature = h.AddFeature(FeatureStatus.Planning, AutomationLevel.Gated);

        var gated = NextActionEvaluator.ForStage(h.Context, feature.ProjectId, AutomationLevel.Gated, FeatureStatus.Analysis);
        var full = NextActionEvaluator.ForStage(h.Context, feature.ProjectId, AutomationLevel.Full, FeatureStatus.Analysis);

        Assert.Equal(NextActionKind.AwaitingRun, gated.Kind);
        Assert.Equal(NextActionKind.WillStart, full.Kind);
    }
}
