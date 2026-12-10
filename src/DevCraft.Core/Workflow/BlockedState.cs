using DevCraft.Core.Data;
using DevCraft.Core.Domain;

namespace DevCraft.Core.Workflow;

/// <summary>What the blocked-state rules look at, gathered once by <see cref="BlockedState.Facts"/>.</summary>
public sealed record BlockedFacts(
    bool ResolverRunning,
    bool HasBlockedAgent,
    bool AgentGated,
    AutomationLevel Automation,
    bool RunRequested,
    bool CopyAssigned,
    bool CopyQuarantined,
    bool LimitReached,
    bool ResolverTried);

/// <summary>
/// Rules for a blocked Feature shared by the operator's Run, the scheduler and the Board (WI-133 R5.5, R5.7, TASK-031,
/// TASK-073), so they never disagree about whether a resolver can start and why it does not.
/// </summary>
public static class BlockedState
{
    public const string NoBlockedAgent =
        "This Feature is blocked and there is no Blocked agent for its Project, so Run cannot start a resolver. Answer in the Feature log and Unblock, or add a Blocked agent.";

    public const string CopyQuarantined =
        "This Feature is blocked and its working copy is quarantined, so Run cannot start a resolver. Clean the copy, or answer in the Feature log and Unblock.";

    public const string NoCopy =
        "This Feature is blocked and has no working copy, so Run cannot start a resolver. Answer in the Feature log and Unblock to resume.";

    /// <summary>The facts for a blocked Feature; its WorkItem must be loaded, its Repo is loaded when missing.</summary>
    public static BlockedFacts Facts(DevCraftDbContext db, Feature feature, int limit)
    {
        var agent = AgentSelector.Find(db, feature.ProjectId, FeatureStatus.Blocked);
        var repo = feature.Repo ?? (feature.RepoId is { } repoId ? db.Repos.Find(repoId) : null);
        var blockedAt = new FeatureWorkflow(db, SystemClock.Instance).LatestBlock(feature.Id)?.LogDate;
        return new BlockedFacts(
            feature.IsActive,
            agent is not null,
            agent?.Gated ?? false,
            feature.WorkItem.AutomationLevel,
            feature.RunRequested,
            repo is not null,
            repo is not null && repo.CleanupStatus != RepoCleanupStatus.None,
            ResolutionBudget.Exhausted(feature, limit),
            blockedAt is { } at && ResolverTried(db, feature.Id, at));
    }

    /// <summary>Why the blocked Feature is not moving. The order follows the scheduler's checks.</summary>
    public static BlockedReason Reason(BlockedFacts facts)
    {
        if (facts.ResolverRunning)
        {
            return BlockedReason.ResolverRunning;
        }

        if (!facts.HasBlockedAgent)
        {
            return BlockedReason.NoBlockedAgent;
        }

        if (facts.CopyQuarantined)
        {
            return BlockedReason.Quarantined;
        }

        if (!facts.CopyAssigned)
        {
            // Released by Reset Repository: it gets no copy on its own, and Run is refused (D6, R5.5).
            return BlockedReason.AwaitingOperator;
        }

        if (facts.RunRequested)
        {
            return BlockedReason.RunQueued;
        }

        if (facts.Automation == AutomationLevel.None)
        {
            // At level None only the operator's Run starts a resolver and the limit does not bind it (R5.5, A14), so the
            // limit is never the reason shown (PR #11 review nit 2).
            return facts.ResolverTried ? BlockedReason.AwaitingOperator : BlockedReason.WaitingForRun;
        }

        if (facts.LimitReached)
        {
            return BlockedReason.LimitReached;
        }

        if (facts.ResolverTried)
        {
            return BlockedReason.AwaitingOperator;
        }

        return facts.Automation == AutomationLevel.None || (facts.Automation == AutomationLevel.Gated && facts.AgentGated)
            ? BlockedReason.WaitingForRun
            : BlockedReason.RunQueued;
    }

    /// <summary>Why Run on this blocked Feature is refused, or null when it is accepted: the request would never be consumed.</summary>
    public static string? RunRefusal(BlockedFacts facts) =>
        !facts.HasBlockedAgent ? NoBlockedAgent
        : facts.CopyQuarantined ? CopyQuarantined
        : !facts.CopyAssigned ? NoCopy
        : null;

    /// <summary>The card words for a reason; the UI uses the same words (models.ts blockedReasonText).</summary>
    public static string Label(BlockedReason reason) => reason switch
    {
        BlockedReason.WaitingForRun => "Blocked: waiting for Run",
        BlockedReason.RunQueued => "Blocked: resolver queued",
        BlockedReason.NoBlockedAgent => "Blocked: no Blocked agent",
        BlockedReason.LimitReached => "Blocked: resolution limit reached",
        BlockedReason.Quarantined => "Blocked: copy quarantined",
        BlockedReason.ResolverRunning => "Blocked: resolver running",
        _ => "Blocked: awaiting operator",
    };

    /// <summary>What the operator can do about a reason.</summary>
    public static string Action(BlockedReason reason) => reason switch
    {
        BlockedReason.WaitingForRun => "Press Run to start the Blocked agent, or answer in the Feature log and Unblock.",
        BlockedReason.RunQueued => "The Blocked agent starts when a slot or working copy is free.",
        BlockedReason.NoBlockedAgent => "Answer in the Feature log and Unblock, or add a Blocked agent.",
        BlockedReason.LimitReached => "Answer in the Feature log, then Unblock, or press Run to allow another attempt.",
        BlockedReason.Quarantined => "Clean the working copy, or answer in the Feature log and Unblock.",
        BlockedReason.ResolverRunning => "The Blocked agent is working on the block.",
        _ => "Read the Feature log, answer there, then Unblock, or press Run to try again.",
    };

    /// <summary>
    /// A resolver already ran for the block at <paramref name="blockedAt"/>, other than one a restart released (PD3). With
    /// <paramref name="asOf"/> only resolvers started by then count.
    /// </summary>
    public static bool ResolverTried(DevCraftDbContext db, Guid featureId, DateTime blockedAt, DateTime? asOf = null)
    {
        var until = asOf ?? DateTime.MaxValue;
        return db.AgentRuns.Any(r => r.FeatureId == featureId && r.Kind == AgentRunKind.Blocked && r.StartedAt >= blockedAt && r.StartedAt <= until
                                     && (r.Outcome == null || r.Outcome != AgentRunOutcome.Released));
    }
}
