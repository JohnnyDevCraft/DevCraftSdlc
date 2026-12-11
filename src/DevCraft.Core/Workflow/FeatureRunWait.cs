using DevCraft.Core.Data;
using DevCraft.Core.Domain;

namespace DevCraft.Core.Workflow;

/// <summary>
/// Whether a Feature waits for the operator's Run, and why a blocked one is not moving. One rule for the board card and
/// the Work Item detail's Feature row, so both offer the same actions (WI-143 D13; moved from <c>FeatureEndpoints</c>).
/// </summary>
public static class FeatureRunWait
{
    /// <summary>The Run wait and, for a blocked Feature, the blocked-state reason from the scheduler's own rules (WI-133 TASK-031).</summary>
    public static (bool Waiting, BlockedReason? Reason) For(Feature feature, IReadOnlyList<Agent> agents, DevCraftDbContext db, int maxBlockResolutionAttempts)
    {
        if (feature.Status == FeatureStatus.Approval)
        {
            // Run in Approval relaunches local reviews that ended without completing (PR #16 review B1).
            var retry = !feature.IsActive && !feature.RunRequested
                        && !db.AgentRuns.Any(r => r.FeatureId == feature.Id && r.EndedAt == null)
                        && IncompleteReviews.Names(db, feature).Count > 0;
            return (retry, null);
        }

        if (feature.Status != FeatureStatus.Blocked)
        {
            return (WaitingForOperator(feature, agents), null);
        }

        var facts = BlockedState.Facts(db, feature, maxBlockResolutionAttempts);
        var reason = BlockedState.Reason(facts);
        var waiting = BlockedState.RunRefusal(facts) is null
                      && reason is BlockedReason.WaitingForRun or BlockedReason.LimitReached or BlockedReason.AwaitingOperator;
        return (waiting, reason);
    }

    /// <summary>
    /// A step that waits for the operator's Run (UI-9, UI-16). A Feature with no working copy can be Run: the allocator
    /// gives it a copy only after Run is pressed (AFC-10), so requiring a copy here meant Run never appeared (WI-4 R3.4).
    /// </summary>
    public static bool WaitingForOperator(Feature feature, IReadOnlyList<Agent> agents)
    {
        if (feature.IsActive || feature.RunRequested || !FeatureLifecycle.IsOpen(feature.Status)
            || feature.Status is FeatureStatus.Approval)
        {
            return false;
        }

        var agent = agents.FirstOrDefault(a => a.Status == feature.Status && a.ProjectId == feature.ProjectId)
                    ?? agents.FirstOrDefault(a => a.Status == feature.Status && a.ProjectId == null);
        if (agent is null)
        {
            return false;
        }

        return feature.WorkItem.AutomationLevel switch
        {
            AutomationLevel.None => true,
            AutomationLevel.Gated => agent.Gated,
            _ => false,
        };
    }
}
