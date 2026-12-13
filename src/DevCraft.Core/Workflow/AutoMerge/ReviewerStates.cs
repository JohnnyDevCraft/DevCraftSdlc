using DevCraft.Core.Data;
using DevCraft.Core.Domain;

namespace DevCraft.Core.Workflow.AutoMerge;

/// <summary>
/// What each required reviewer said about one commit (WI-145 R8, R11): the latest run at that commit since the Feature
/// entered Approval. The current configuration decides who is required, so an added reviewer counts at once.
/// </summary>
public static class ReviewerStates
{
    /// <param name="head">The commit to merge; null when it is not known, and then nobody has approved it.</param>
    public static IReadOnlyList<ReviewerState> For(DevCraftDbContext db, Feature feature, string? head)
    {
        var runs = head is null
            ? []
            : db.AgentRuns.Where(r => r.FeatureId == feature.Id && r.Kind == AgentRunKind.Review
                                      && r.StartedAt >= feature.StatusChangedAt && r.ReviewedCommit == head)
                .OrderByDescending(r => r.StartedAt)
                .ToList();
        return AgentSelector.ReviewAgentsFor(db, feature.ProjectId)
            .Select(a => new ReviewerState(a.Id, a.Name, ResultOf(runs.FirstOrDefault(r => r.ReviewAgentId == a.Id))))
            .ToList();
    }

    private static ReviewerResult ResultOf(AgentRun? run) => run switch
    {
        null => ReviewerResult.NotStarted,
        { EndedAt: null } => ReviewerResult.Running,
        { Outcome: AgentRunOutcome.Completed, ReviewVerdict: ReviewVerdict.Approved } => ReviewerResult.Approved,
        { Outcome: AgentRunOutcome.Completed, ReviewVerdict: ReviewVerdict.Blocking } => ReviewerResult.Blocking,
        { Outcome: AgentRunOutcome.Completed } => ReviewerResult.NoVerdict,
        _ => ReviewerResult.Failed,
    };
}
