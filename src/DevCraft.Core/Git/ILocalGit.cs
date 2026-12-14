using DevCraft.Core.Automation;

namespace DevCraft.Core.Git;

/// <summary>
/// The Git reads and the one merge local-only repositories need (WI-143 R6, R8, R10). Kept apart from
/// <see cref="IGitInspector"/>: nothing here pushes, fetches or talks to a network.
/// </summary>
public interface ILocalGit
{
    /// <summary><c>git remote</c>: remote names, none (local-only), or the Git error.</summary>
    RemotesResult Remotes(string path);

    /// <summary>
    /// The effective <c>origin</c>, as <c>git remote get-url origin</c> reports it (worktrees, included config and
    /// <c>insteadOf</c> honoured): found, no origin, or unavailable (WI-151 R2).
    /// </summary>
    OriginResult Origin(string path);

    /// <summary>
    /// The configured base when set (it must exist); else <c>main</c> or <c>master</c>, whichever exists alone. None or
    /// both is an error naming the repository and <c>Git.BaseBranch</c> (R6.4).
    /// </summary>
    BaseResult ResolveLocalBase(string path, string? configuredBase);

    /// <summary>The commit a branch or ref points at, or null when it does not exist.</summary>
    string? Tip(string path, string reference);

    /// <summary>The merge base of two refs, or null when they share no history or Git fails.</summary>
    string? MergeBase(string path, string left, string right);

    /// <summary>True when <paramref name="ancestor"/> is reachable from <paramref name="descendant"/>.</summary>
    bool IsAncestor(string path, string ancestor, string descendant);

    /// <summary>Commits on <paramref name="feature"/> that are not on <paramref name="baseRef"/>.</summary>
    int CommitsAhead(string path, string baseRef, string feature);

    IReadOnlyList<WorktreeEntry> Worktrees(string path);

    MergePreviewResult MergePreview(string path, string baseRef, string feature);

    /// <summary>The installed Git version, or null when it cannot be read.</summary>
    Version? GitVersion();

    /// <summary><c>git checkout {branch} --</c>.</summary>
    GitResult Checkout(string path, string branch);

    /// <summary>
    /// <c>git merge --no-ff -m "Merge branch '{feature}'" {commit}</c>: the verified commit is merged, not whatever the branch
    /// name points at by then (PR #16 security review 2). Never followed by an abort (D5).
    /// </summary>
    GitResult MergeNoFf(string path, string feature, string commit);

    /// <summary>A merge, rebase, cherry-pick or revert is in progress in the copy.</summary>
    bool OperationInProgress(string path);

    /// <summary>The second parent of a commit, or null for a non-merge commit.</summary>
    string? SecondParent(string path, string commit);

    /// <summary><c>user.name</c> and <c>user.email</c> both resolve in the copy.</summary>
    bool HasIdentity(string path);

    /// <summary>True when the working tree and index have no changes and no untracked files.</summary>
    bool IsClean(string path);

    /// <summary>The tree of a commit, or null.</summary>
    string? TreeOf(string path, string commit);

    /// <summary>True when a tracked file differs from the checked-out commit, and when Git cannot say.</summary>
    bool HasTrackedChanges(string path);

    /// <summary>
    /// A separate working folder holding <paramref name="tree"/>, detached, as a commit with the two parents a merge would have
    /// (WI-145 R36). No branch moves and no merge runs.
    /// </summary>
    GitResult AddMergedWorktree(string path, string folder, string tree, string baseCommit, string featureCommit);

    /// <summary>Removes a folder <see cref="AddMergedWorktree"/> made, with the build output in it.</summary>
    GitResult RemoveWorktree(string path, string folder);
}
