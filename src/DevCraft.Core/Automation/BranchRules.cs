namespace DevCraft.Core.Automation;

/// <summary>What the base branch's rules say about merging. Null methods mean the rules name none.</summary>
public sealed record BranchRules(bool QueueRequired, bool LinearHistory, IReadOnlyList<string>? AllowedMethods)
{
    /// <summary>A merge commit when allowed, else squash, else rebase (C4); null when nothing is allowed.</summary>
    public MergeMethod? Choose(PullRequestSnapshot pr) =>
        QueueRequired ? MergeMethod.Queue
        : pr.MergeAllowed && !LinearHistory && Allows("merge") ? MergeMethod.Merge
        : pr.SquashAllowed && Allows("squash") ? MergeMethod.Squash
        : pr.RebaseAllowed && Allows("rebase") ? MergeMethod.Rebase
        : null;

    private bool Allows(string method) => AllowedMethods is null || AllowedMethods.Contains(method, StringComparer.OrdinalIgnoreCase);
}
