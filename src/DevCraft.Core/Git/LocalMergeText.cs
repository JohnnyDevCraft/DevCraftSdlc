using DevCraft.Core.Domain;

namespace DevCraft.Core.Git;

/// <summary>What Merge Locally says (WI-143 R10): each refusal names what failed and the next step.</summary>
public static class LocalMergeText
{
    public const string OpenRun = "Merge Locally waits while a run of the Feature is open; let it finish or stop it, then try again.";

    public const string NoCopy = "The Feature has no working copy, so there is nothing to merge.";

    public static string NotApproval(FeatureStatus status) => $"Merge Locally needs a Feature in Approval; this one is in {status}.";

    public static string Missing(string path) => $"The working copy {path} is missing.";

    public static string RemotesUnreadable(string? error) => $"DevCraft could not read the repository's remotes, so nothing was merged. Git said: {error}";

    public static string HasRemote(string path) => $"{path} has a remote, so it goes through a pull request; Merge Locally is only for repositories with no remote.";

    public static string NoBranch(string? branch, string path) => branch is null
        ? $"The Feature has no branch to merge in {path}."
        : $"The feature branch {branch} does not exist in {path}.";

    public static string NotReviewed(LocalMergeTarget target) =>
        $"The tip of {target.FeatureBranch} ({Short(target.Tip)}) has not been reviewed"
        + (target.ReviewedCommit is null ? "" : $"; the reviews cover {Short(target.ReviewedCommit)}")
        + ". DevCraft runs the reviews again on the new tip; merge once they finish.";

    public static string ReviewIncomplete(LocalMergeTarget target, IReadOnlyList<string> reviewers) =>
        $"The review by {string.Join(", ", reviewers)} of {target.FeatureBranch} ({Short(target.Tip)}) did not complete; Run it again, then merge once it finishes.";

    public static string Preview(LocalMergeTarget target) =>
        $"Merge {target.FeatureBranch} at {target.Tip} into {target.BaseBranch} in {target.Path} with `{LocalMerge.Method} {target.Tip}`. "
        + "The branch is kept. A successful merge completes the Feature.";

    public static string InterruptedOnBase(LocalMergeTarget target) =>
        $"DevCraft's merge of {target.FeatureBranch} ({Short(target.Tip)}) is already on {target.BaseBranch} but was not recorded. "
        + "Confirm to record it and complete the Feature; nothing is merged again.";

    public static string Changed(LocalMergeTarget target, string? expected) =>
        $"{target.FeatureBranch} changed since the preview (expected {Short(expected)}, now {Short(target.Tip)}); review the new preview and confirm again.";

    public static string OldGit(Version? version) => version is null
        ? $"DevCraft could not read the Git version; Merge Locally needs Git {LocalMerge.MinimumGit} or later."
        : $"Git {version} is installed; Merge Locally needs Git {LocalMerge.MinimumGit} or later to preview conflicts.";

    public static string BaseInWorktree(LocalMergeTarget target, string worktree) =>
        $"{target.BaseBranch} is checked out in another worktree, {worktree}; switch that worktree to another branch, then try again.";

    public static string Dirty(string path) => $"{path} has uncommitted changes; commit or stash them yourself, then try again. Nothing was changed.";

    public static string InProgress(string path) => $"A merge, rebase, cherry-pick or revert is in progress in {path}; finish or abort it yourself, then try again.";

    public static string Held(string path, string feature) => $"{path} is also assigned to the Feature {feature}, which may be writing to it; merge once it is released.";

    public static string NoIdentity(string path) =>
        $"Git has no user.name or user.email for {path}; set them (git config user.name / user.email), then try again.";

    public static string Conflicts(LocalMergeTarget target, IReadOnlyList<string> paths) =>
        $"Merging {target.FeatureBranch} into {target.BaseBranch} would conflict in: {string.Join(", ", paths)}. Nothing was changed. "
        + $"Merge it yourself in {target.Path} (git checkout {target.BaseBranch}, git merge --no-ff {target.FeatureBranch}, resolve, commit), then Recheck.";

    public static string CheckoutFailed(LocalMergeTarget target, string output) =>
        $"git checkout {target.BaseBranch} failed in {target.Path}: {output.Trim()} The copy is still on {target.FeatureBranch}; nothing was merged.";

    public static string LeftInProgress(LocalMergeTarget target, string output) =>
        $"git merge --no-ff of {target.FeatureBranch} ({Short(target.Tip)}) stopped in {target.Path} and left the merge in progress: {output.Trim()} "
        + $"DevCraft left it as it is. Finish it with `git merge --continue` there (or undo it with `git merge --abort`), then Recheck.";

    public static string MergeFailed(LocalMergeTarget target, string output, bool switchedBack) =>
        $"git merge --no-ff of {target.FeatureBranch} ({Short(target.Tip)}) failed in {target.Path}: {output.Trim()} "
        + (switchedBack ? $"The copy is back on {target.FeatureBranch}." : $"The copy stays on {target.BaseBranch}; switch it back with git checkout {target.FeatureBranch}.");

    public static string Unverified(LocalMergeTarget target, string? head) =>
        $"The merge commit {Short(head)} on {target.BaseBranch} does not have {Short(target.Tip)} as its second parent; check {target.Path}, then Recheck.";

    public static string NotValidated(LocalMergeTarget target) =>
        $"Merging {target.FeatureBranch} into {target.BaseBranch} would not give the files that were built and tested. Nothing was changed.";

    public static string OtherTree(LocalMergeTarget target, string? head) =>
        $"The merge commit {Short(head)} on {target.BaseBranch} does not hold the files that were built and tested; a Git hook may have changed them. Check {target.Path}.";

    public static string Merged(LocalMergeTarget target, string? commit) =>
        $"Merged {target.FeatureBranch} ({Short(target.Tip)}) into {target.BaseBranch} locally with merge commit {Short(commit)}; the branch is kept.";

    public static string MergedManually(LocalMergeTarget target, string? baseTip) =>
        $"{target.FeatureBranch} ({Short(target.ReviewedCommit ?? target.Tip)}) is already on {target.BaseBranch} at {Short(baseTip)}: merged by hand. Complete the Feature when ready.";

    public static string NotOnBase(LocalMergeTarget target) =>
        $"{Short(target.ReviewedCommit ?? target.Tip)} is not on {target.BaseBranch} yet; merge it, then Recheck. A squash merge is not recognised.";

    public const string BranchNotMerged =
        "The Feature's branch is not merged into the base in its local-only repository.";

    private static string Short(string? commit) => commit is null ? "none" : commit.Length > 12 ? commit[..12] : commit;
}
