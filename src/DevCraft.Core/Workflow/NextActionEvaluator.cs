using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Core.Workflow;

/// <summary>
/// The scheduler's per-Feature rules stated once (WI-140 R4): the automation loop decides run candidates with it, the
/// manifest reports the next step with it and DevCraft Announce speaks the next action from it. It only reads; the
/// resolver escalation entry stays in the engine (R4.3). Agent slots and working copies are decided at launch (R4.5).
/// </summary>
public static class NextActionEvaluator
{
    /// <summary>
    /// The next action for <paramref name="feature"/> as committed. Its WorkItem must be loaded; its Repo is loaded when
    /// missing. With <paramref name="ignoreActiveRun"/> an open run is ignored, so a report that just moved the Feature
    /// yields the next stage's action rather than "running". With <paramref name="asOf"/> the resolver rules read the runs
    /// as they were at that commit: a run started after it (the scheduler acting on the commit) is not yet counted.
    /// </summary>
    public static NextActionResult ForFeature(DevCraftDbContext db, Feature feature, int resolutionLimit, bool ignoreActiveRun = false, DateTime? asOf = null)
    {
        var status = feature.Status;
        if (status is FeatureStatus.Complete or FeatureStatus.Canceled)
        {
            return new NextActionResult(NextActionKind.Closed, null, ClosedStatus: status, Reason: $"The Feature is {status}.");
        }

        if (status == FeatureStatus.Approval)
        {
            var reviewers = AgentSelector.ReviewAgentsFor(db, feature.ProjectId).Select(a => a.Name).ToList();
            return new NextActionResult(NextActionKind.AwaitingApproval, null, ReviewAgents: reviewers, Reason: AutoMerge.MergeStateStore.Find(db, feature.Id)?.ReasonText ?? "The Feature waits for its reviews and a merge.");
        }

        if (feature.IsActive && !ignoreActiveRun)
        {
            return new NextActionResult(NextActionKind.Running, status, Reason: "A run of the Feature is open.");
        }

        var repo = feature.Repo ?? (feature.RepoId is { } repoId ? db.Repos.Find(repoId) : null);
        if (repo is null)
        {
            return new NextActionResult(NextActionKind.NoCopy, status, Reason: "The Feature has no working copy.");
        }

        if (status == FeatureStatus.Implementation && PullRequestPending(db, feature.Id))
        {
            return new NextActionResult(NextActionKind.PullRequestPending, null, Reason: "DevCraft creates the pull request.");
        }

        // A quarantined copy starts no automatic run, for example when a stopped agent left it dirty (D7).
        if (repo.CleanupStatus != RepoCleanupStatus.None && !feature.RunRequested)
        {
            return new NextActionResult(NextActionKind.Quarantined, status, Reason: "The working copy is quarantined.");
        }

        var agent = AgentSelector.Find(db, feature);
        if (agent is null)
        {
            return new NextActionResult(NextActionKind.NoAgent, status, Reason: $"No agent is configured for {status}.");
        }

        if (!Eligible(feature.WorkItem.AutomationLevel, agent.Gated, feature.RunRequested))
        {
            return Awaiting(status, agent);
        }

        if (status == FeatureStatus.Blocked)
        {
            return Resolver(db, feature, agent, resolutionLimit, asOf);
        }

        return new NextActionResult(NextActionKind.WillStart, status, agent.Name, agent.Id, agent.Gated, Reason: "The stage's agent starts automatically.");
    }

    /// <summary>
    /// The prospective action for <paramref name="stage"/> of a Project at <paramref name="automation"/> (the manifest's
    /// next step). It never looks at slots, open runs or copies.
    /// </summary>
    public static NextActionResult ForStage(DevCraftDbContext db, Guid projectId, AutomationLevel automation, FeatureStatus stage)
    {
        var agent = AgentSelector.Find(db, projectId, stage);
        if (agent is null)
        {
            return new NextActionResult(NextActionKind.NoAgent, stage, Reason: $"No agent is configured for {stage}.");
        }

        return Eligible(automation, agent.Gated, runRequested: false)
            ? new NextActionResult(NextActionKind.WillStart, stage, agent.Name, agent.Id, agent.Gated, Reason: "The stage's agent starts automatically.")
            : Awaiting(stage, agent);
    }

    /// <summary>The loop's eligibility formula (AU rules, R4.4): Run, Full, or Gated with an ungated agent.</summary>
    public static bool Eligible(AutomationLevel automation, bool agentGated, bool runRequested) =>
        runRequested || automation == AutomationLevel.Full || (automation == AutomationLevel.Gated && !agentGated);

    /// <summary>Implementation finished (its latest run completed) and the pull request is not created yet.</summary>
    public static bool PullRequestPending(DevCraftDbContext db, Guid featureId)
    {
        var run = db.AgentRuns
            .Where(r => r.FeatureId == featureId && r.Kind == AgentRunKind.StepAgent && r.Status == FeatureStatus.Implementation)
            .OrderByDescending(r => r.StartedAt)
            .FirstOrDefault();
        return run is { Outcome: AgentRunOutcome.Completed, PullRequestDone: false };
    }

    private static NextActionResult Awaiting(FeatureStatus stage, Agent agent) =>
        new(NextActionKind.AwaitingRun, stage, agent.Name, agent.Id, agent.Gated, Reason: "The stage waits for Run.");

    /// <summary>
    /// The resolver rules (WI-133 R5.1 to R5.6). The operator's Run always grants one attempt; otherwise one resolver per
    /// block, and none once the budget is used up. A restart-released resolver does not count as having tried (PD3).
    /// </summary>
    private static NextActionResult Resolver(DevCraftDbContext db, Feature feature, Agent agent, int limit, DateTime? asOf)
    {
        var block = new FeatureWorkflow(db, SystemClock.Instance).LatestBlock(feature.Id);
        var byPullRequest = PullRequestBlocks.IsPullRequestBlock(block?.Content);
        NextActionResult Result(NextActionKind kind, string reason, bool escalate = false) =>
            new(kind, FeatureStatus.Blocked, agent.Name, agent.Id, agent.Gated, NeedsEscalation: escalate, BlockedByPullRequest: byPullRequest, Reason: reason);

        if (block?.LogDate is not { } blockedAt)
        {
            return Result(NextActionKind.ResolverAlreadyTried, "No block entry was found in the Feature log.");
        }

        // The operator's Run always grants one attempt, even at a limit of 0: the limit stops automatic starts only (PD6).
        if (feature.RunRequested)
        {
            return Result(NextActionKind.ResolverMayStart, "The operator pressed Run.");
        }

        if (BlockedState.ResolverTried(db, feature.Id, blockedAt, asOf))
        {
            return Result(NextActionKind.ResolverAlreadyTried, "A resolver already tried this block.");
        }

        if (!ResolutionBudget.Exhausted(AttemptsAsOf(db, feature, asOf), limit))
        {
            return Result(NextActionKind.ResolverMayStart, "A resolver agent may try to answer the block.");
        }

        return Result(NextActionKind.ResolverLimitReached, "The automatic resolution limit is reached.", ResolutionBudget.NeedsEscalation(feature, block));
    }

    /// <summary>The attempt count at <paramref name="asOf"/>: each resolver started since then counted one (WI-133 R5.2).</summary>
    private static int AttemptsAsOf(DevCraftDbContext db, Feature feature, DateTime? asOf)
    {
        var attempts = ResolutionBudget.Attempts(feature);
        if (asOf is not { } at)
        {
            return attempts;
        }

        var since = db.AgentRuns.Count(r => r.FeatureId == feature.Id && r.Kind == AgentRunKind.Blocked && r.StartedAt > at);
        return Math.Max(0, attempts - since);
    }
}
