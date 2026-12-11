namespace DevCraft.Core.Automation;

/// <summary>The words DevCraft logs and blocks with on the local-only path (WI-143 R6.3, R7.2).</summary>
public static class LocalOnlyText
{
    public const string PrNotRequired = "Local-only repository — PR not required";

    public const string RemotesUnreadable = "DevCraft could not tell whether the repository has a remote, so nothing was started or published. Fix the repository and Run again. Git said: ";

    public static string NoBranch(string path) =>
        $"The local-only Feature has no branch: the run reported none and {path} is not on a branch. Check out the feature branch and Run again.";

    public static string BranchIsBase(string branch) =>
        $"The local-only Feature's branch is the base branch {branch}. Commit the work on a feature branch and Run again.";

    public static string NoCommits(string branch, string baseBranch) =>
        $"The local-only Feature's branch {branch} has no commit beyond {baseBranch}. Commit the work on {branch} and Run again.";

    public static string UnsafeBranch(string branch) =>
        $"The branch \"{branch}\" is not accepted, so the Feature did not move to Approval. {Git.BranchNames.Rule} Rename it (git branch -m), report the new name, then Unblock.";

    public static string MissingBranch(string branch, string path) =>
        $"The local-only Feature's branch {branch} does not exist in {path}. Check the branch name and Run again.";
}
