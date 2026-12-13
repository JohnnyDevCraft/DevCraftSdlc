using DevCraft.Core.Domain;

namespace DevCraft.Core.Workflow.AutoMerge;

/// <summary>
/// The one decision about automatic merging (WI-145 R7), used by the loop, the last check before a merge, the API and both
/// clients. Pure: it reads nothing. Whatever is missing, unknown or stale adds a reason, and only an input with no reason at
/// all is ready.
/// </summary>
public static class AutoMergeEvaluator
{
    public static AutoMergeDecision Evaluate(AutoMergeInput input)
    {
        if (input.Request == MergeRequestOutcome.Merged)
        {
            return Decide(input, [AutoMergeReasons.Merged(byDevCraft: true)]);
        }

        if (input.FeatureStatus != FeatureStatus.Approval)
        {
            return Decide(input, [AutoMergeReasons.NotInApproval]);
        }

        var reasons = new List<AutoMergeReason>();
        reasons.AddRange(ReviewReasons(input.Reviewers));
        reasons.AddRange(EvidenceReasons(input.Evidence));
        reasons.AddRange(input.Holds);
        // A stable sort: what a person must do comes before what clears by itself, holds after both.
        reasons = reasons.OrderBy(Rank).ToList();

        // A request that was made, or failed, for this head decides the status: nothing is sent twice (R25, R26).
        if (RequestReason(input) is { } request)
        {
            reasons.Insert(0, request);
        }

        // Everything else is fine, but the rules that pick the merge method could not be read: not ready until they are.
        if (reasons.Count == 0 && input.RulesError is { } rules)
        {
            reasons.Add(PullRequestReasons.RulesUnreadable(rules, input.RulesFailures));
        }

        if (AutoMergeReasons.SwitchOff(input.ProjectSwitch, input.ServiceSwitch) is { } off)
        {
            reasons.Add(off);
        }

        return Decide(input, reasons.Count == 0 ? [AutoMergeReasons.Ready] : reasons);
    }

    private static AutoMergeDecision Decide(AutoMergeInput input, IReadOnlyList<AutoMergeReason> reasons) =>
        new(reasons[0].Status, reasons, input.ProjectSwitch, input.ServiceSwitch);

    private static IEnumerable<AutoMergeReason> ReviewReasons(IReadOnlyList<ReviewerState> reviewers)
    {
        if (reviewers.Count == 0)
        {
            yield return AutoMergeReasons.NoReviewers;
            yield break;
        }

        var blocking = Names(reviewers, ReviewerResult.Blocking);
        var ended = Names(reviewers, ReviewerResult.NoVerdict, ReviewerResult.Failed);
        var open = Names(reviewers, ReviewerResult.NotStarted, ReviewerResult.Running);
        if (blocking.Count > 0)
        {
            yield return AutoMergeReasons.ReviewBlocking(blocking);
        }

        if (ended.Count > 0)
        {
            yield return AutoMergeReasons.ReviewsIncomplete(ended);
        }

        if (open.Count > 0)
        {
            yield return AutoMergeReasons.ReviewsOpen(open);
        }
    }

    private static List<string> Names(IReadOnlyList<ReviewerState> reviewers, params ReviewerResult[] results) =>
        reviewers.Where(r => results.Contains(r.Result)).Select(r => r.Name).ToList();

    private static IEnumerable<AutoMergeReason> EvidenceReasons(MergeEvidence? evidence) =>
        evidence switch
        {
            null => [AutoMergeReasons.NotReadYet],
            { Reasons.Count: > 0 } => evidence.Reasons,
            { Satisfied: true, Head: not null } => [],
            _ => [AutoMergeReasons.NotReadYet],
        };

    private static AutoMergeReason? RequestReason(AutoMergeInput input) => input.Request switch
    {
        MergeRequestOutcome.Requested => AutoMergeReasons.Merging,
        MergeRequestOutcome.Queued => AutoMergeReasons.Queued,
        MergeRequestOutcome.Refused => AutoMergeReasons.Refused(input.RequestError),
        MergeRequestOutcome.Unknown => AutoMergeReasons.RequestUnknown,
        _ => null,
    };

    private static int Rank(AutoMergeReason reason) =>
        reason.Status == AutoMergeStatus.Held ? 2 : reason.NeedsPerson ? 0 : 1;
}
