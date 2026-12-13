namespace DevCraft.Core.Automation;

/// <summary>
/// What the base branch's rulesets say about merging. Null methods mean the rules name none. Classic branch protection is not
/// in the rulesets: its merge queue and linear history come from the pull request read (Code Review finding 2).
/// </summary>
public sealed record BranchRules(bool QueueRequired, bool LinearHistory, IReadOnlyList<string>? AllowedMethods)
{
    /// <summary>
    /// The queue when a ruleset or classic protection requires one, else a merge commit when allowed, else squash, else rebase
    /// (C4); null when nothing is allowed. A queue branch never gets <c>gh pr merge</c>, which would defer the merge (R24).
    /// </summary>
    public MergeMethod? Choose(PullRequestSnapshot pr) =>
        QueueRequired || pr.MergeQueueEnabled ? MergeMethod.Queue
        : pr.MergeAllowed && !LinearHistory && !pr.LinearHistory && Allows("merge") ? MergeMethod.Merge
        : pr.SquashAllowed && Allows("squash") ? MergeMethod.Squash
        : pr.RebaseAllowed && Allows("rebase") ? MergeMethod.Rebase
        : null;

    private bool Allows(string method) => AllowedMethods is null || AllowedMethods.Contains(method, StringComparer.OrdinalIgnoreCase);
}
