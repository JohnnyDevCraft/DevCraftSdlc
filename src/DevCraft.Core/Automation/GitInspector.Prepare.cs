using DevCraft.Core.Git;

namespace DevCraft.Core.Automation;

/// <summary>Puts a copy on a pull request's commit for its reviews (WI-145 R12). Never destructive.</summary>
public sealed partial class GitInspector
{
    public string? HeadCommit(string path)
    {
        var (exitCode, output) = Run(path, null, ReadOnlyEnvironment, "rev-parse", "--verify", "--quiet", "HEAD");
        return exitCode == 0 && CommitHash.IsFull(output.Trim()) ? output.Trim() : null;
    }

    public GitPrepareResult PrepareBranch(string path, string branch, string commit)
    {
        if (!Exists(path))
        {
            return Refuse("it is not a git working copy");
        }

        if (!BranchNames.IsSafe(branch) || !CommitHash.IsFull(commit))
        {
            return Refuse($"the branch name or commit is not accepted. {BranchNames.Rule}");
        }

        if (IsDirty(path))
        {
            return Refuse("it has uncommitted changes");
        }

        var (fetchExit, fetchOutput) = Run(path, PullTimeout, NetworkEnvironment(Environment.GetEnvironmentVariable), "fetch", "--end-of-options", "origin");
        if (fetchExit != 0)
        {
            return Refuse("git fetch failed: " + StripCredentials(fetchOutput.Trim()));
        }

        var remote = "refs/remotes/origin/" + branch;
        var known = Run(path, "rev-parse", "--verify", "--quiet", "refs/heads/" + branch).ExitCode == 0;
        var (checkoutExit, checkoutOutput) = known
            ? Run(path, "checkout", branch, "--")
            : Run(path, "checkout", "-b", branch, "--track", remote);
        if (checkoutExit != 0)
        {
            return Refuse("git checkout failed: " + StripCredentials(checkoutOutput.Trim()));
        }

        var (mergeExit, mergeOutput) = Run(path, "merge", "--ff-only", remote);
        if (mergeExit != 0)
        {
            return Refuse($"{branch} cannot be fast-forwarded: " + mergeOutput.Trim());
        }

        var head = HeadCommit(path);
        return !CommitHash.Same(head, commit) ? Refuse($"it is at {head ?? "an unknown commit"} after the update, not at {commit}")
            : IsDirty(path) ? Refuse("it has uncommitted changes after the update")
            : new GitPrepareResult(true, "");

        GitPrepareResult Refuse(string why) => new(false, $"{path}: {why}");
    }
}
