using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Core.Workflow;

/// <summary>
/// Reviews that ended without an approval at the current commit: blocking, without a verdict, or not completed (WI-145
/// R12). The operator's Run relaunches those reviewers once; a pass never does. Only a review that did not complete
/// (crashed, timed out, released, canceled) also keeps Merge Locally closed (PR #16 review B1). Runs without a reviewed
/// commit are not counted.
/// </summary>
public static class IncompleteReviews
{
    /// <summary>The comment the operator's Run writes; reviewers whose last run started before it are relaunched once.</summary>
    public const string RetryPrefix = "Run reviews again:";

    /// <summary>
    /// The active review agents, by name, whose latest review run at <paramref name="commit"/> (default: the commit of the
    /// latest review run) since the move to Approval has ended without approving it.
    /// </summary>
    public static IReadOnlyList<string> Names(DevCraftDbContext db, Feature feature, string? commit = null) =>
        NamesOf(db, AgentIds(db, feature, commit, runs => !runs[0].Approved));

    /// <summary>Those whose latest run there did not complete and that have no completed run there: these keep Merge Locally closed.</summary>
    public static IReadOnlyList<string> NotCompleted(DevCraftDbContext db, Feature feature, string? commit = null) =>
        NamesOf(db, AgentIds(db, feature, commit, runs => runs.All(r => !r.Completed)));

    private static IReadOnlyList<string> NamesOf(DevCraftDbContext db, HashSet<Guid> ids)
    {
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
        $"{RetryPrefix} {string.Join(", ", names)} did not approve; the operator asked DevCraft to run "
        + (names.Count == 1 ? "it" : "them") + " again.";

    /// <summary>When the operator last asked for these reviews to run again since the move to Approval, if ever.</summary>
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

    private static HashSet<Guid> AgentIds(DevCraftDbContext db, Feature feature, string? commit, Func<List<ReviewAttempt>, bool> wanted)
    {
        var since = feature.StatusChangedAt;
        var runs = db.AgentRuns.AsNoTracking()
            .Where(r => r.FeatureId == feature.Id && r.Kind == AgentRunKind.Review && r.StartedAt >= since
                        && r.ReviewedCommit != null && r.ReviewAgentId != null)
            .Select(r => new { r.ReviewAgentId, r.ReviewedCommit, r.StartedAt, r.EndedAt, r.Outcome, r.ReviewVerdict })
            .ToList();
        if (runs.Count == 0)
        {
            return [];
        }

        commit ??= runs.MaxBy(r => r.StartedAt)!.ReviewedCommit;
        return runs.Where(r => r.ReviewedCommit == commit)
            .GroupBy(r => r.ReviewAgentId!.Value)
            .Where(g => g.MaxBy(r => r.StartedAt)!.EndedAt != null
                        && wanted(g.OrderByDescending(r => r.StartedAt).Select(r => new ReviewAttempt(
                            r.Outcome == AgentRunOutcome.Completed,
                            r.Outcome == AgentRunOutcome.Completed && r.ReviewVerdict == ReviewVerdict.Approved)).ToList()))
            .Select(g => g.Key)
            .ToHashSet();
    }

    /// <summary>One ended or open run of a reviewer at the commit, newest first.</summary>
    private sealed record ReviewAttempt(bool Completed, bool Approved);
}
