using DevCraft.Core.Data;
using DevCraft.Core.Domain;

namespace DevCraft.Core.Workflow;

/// <summary>
/// Rules for a blocked Feature shared by the operator's Run and the scheduler (WI-133 R5.5, R5.7), so the two never
/// disagree about whether a resolver can start.
/// </summary>
public static class BlockedState
{
    public const string NoBlockedAgent =
        "This Feature is blocked and there is no Blocked agent for its Project, so Run cannot start a resolver. Answer in the Feature log and Unblock, or add a Blocked agent.";

    /// <summary>
    /// Why Run on this blocked Feature is refused, or null when it may be accepted. Only a missing Blocked agent is
    /// refused: the request would otherwise sit unused. A quarantined copy and a missing copy follow the existing start
    /// rules (an operator Run goes through quarantine and gets a copy allocated, R5.7), so they never latch.
    /// </summary>
    public static string? RunRefusal(DevCraftDbContext db, Feature feature) =>
        feature.Status == FeatureStatus.Blocked && AgentSelector.Find(db, feature.ProjectId, FeatureStatus.Blocked) is null
            ? NoBlockedAgent
            : null;
}
