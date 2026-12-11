using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Core.Workflow;

/// <summary>
/// Local reviews that ended without completing (PR #16 review B1). Only a review run that reported (outcome Completed)
/// counts toward the reviewed-commit binding; a crashed, timed-out, released or canceled one leaves Merge Locally closed
/// and is offered to the operator's Run, which relaunches those reviewers once. Local review runs are the ones that
/// record a reviewed commit; pull-request reviews are unchanged.
/// </summary>
public static class IncompleteReviews
{
    /// <summary>The comment the operator's Run writes; reviewers whose last run started before it are relaunched once.</summary>
    public const string RetryPrefix = "Run reviews again:";

    /// <summary>
    /// The active review agents, by name, whose latest local review run at <paramref name="commit"/> (default: the commit
    /// of the latest local review run) since the move to Approval has ended without completing, and that have no completed
    /// run at that commit.
    /// </summary>
    public static IReadOnlyList<string> Names(DevCraftDbContext db, Feature feature, string? commit = null)
    {
        var ids = AgentIds(db, feature, commit);
        if (ids.Count == 0)
        {
            return [];
        }

        return db.ReviewAgents.AsNoTracking()
            .Where(a => a.Active && ids.Contains(a.Id))
            .Select(a => a.Name)
            .AsEnumerable()
            .Order(StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>The comment that records the operator's request to run the incomplete reviews again.</summary>
    public static string RetryText(IReadOnlyList<string> names) =>
        $"{RetryPrefix} {string.Join(", ", names)} did not complete; the operator asked DevCraft to run "
        + (names.Count == 1 ? "it" : "them") + " again.";

    /// <summary>When the operator last asked for the incomplete reviews to run again since the move to Approval, if ever.</summary>
    public static DateTime? RetryRequestedAt(DevCraftDbContext db, Feature feature)
    {
        var since = feature.StatusChangedAt;
        return db.FeatureLogs.AsNoTracking()
            .Where(l => l.FeatureId == feature.Id && l.Type == LogType.Comment && l.LogDate >= since && l.Content != null)
            .Select(l => new { l.LogDate, l.Content })
            .AsEnumerable()
            .Where(l => l.Content!.StartsWith(RetryPrefix, StringComparison.Ordinal))
            .Max(l => l.LogDate);
    }

    private static HashSet<Guid> AgentIds(DevCraftDbContext db, Feature feature, string? commit)
    {
        var since = feature.StatusChangedAt;
        var runs = db.AgentRuns.AsNoTracking()
            .Where(r => r.FeatureId == feature.Id && r.Kind == AgentRunKind.Review && r.StartedAt >= since
                        && r.ReviewedCommit != null && r.ReviewAgentId != null)
            .Select(r => new { r.ReviewAgentId, r.ReviewedCommit, r.StartedAt, r.EndedAt, r.Outcome })
            .ToList();
        if (runs.Count == 0)
        {
            return [];
        }

        commit ??= runs.MaxBy(r => r.StartedAt)!.ReviewedCommit;
        return runs.Where(r => r.ReviewedCommit == commit)
            .GroupBy(r => r.ReviewAgentId!.Value)
            .Where(g =>
            {
                var latest = g.MaxBy(r => r.StartedAt)!;
                return latest.EndedAt != null && latest.Outcome != AgentRunOutcome.Completed
                                              && g.All(r => r.Outcome != AgentRunOutcome.Completed);
            })
            .Select(g => g.Key)
            .ToHashSet();
    }
}
