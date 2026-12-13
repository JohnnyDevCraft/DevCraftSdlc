using DevCraft.Core.Automation;

namespace DevCraft.Core.Workflow.AutoMerge;

/// <summary>The log entry DevCraft writes before it asks for a merge: on what it decided (WI-145 R44).</summary>
public static class MergeEvidenceText
{
    public static string Of(PullRequestSnapshot pr, MergeMethod method, IReadOnlyList<ReviewerState> reviewers) =>
        $"DevCraft asks GitHub to merge commit {pr.HeadCommit} into {pr.BaseRef} at {pr.BaseCommit} ({Name(method)}). "
        + $"Approved by: {AutoMergeReasons.Join(reviewers.Select(r => r.Name))}. "
        + $"Passed checks: {AutoMergeReasons.Join(pr.Checks.Where(c => c.Result == CheckResult.Passed).Select(c => c.Name).Distinct())}.";

    private static string Name(MergeMethod method) => method switch
    {
        MergeMethod.Merge => "merge commit",
        MergeMethod.Squash => "squash",
        MergeMethod.Rebase => "rebase",
        _ => "merge queue",
    };
}
