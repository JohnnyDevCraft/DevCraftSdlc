using System.Diagnostics;
using Credentials = DevCraft.Core.Secrets.UrlCredentials;

namespace DevCraft.Core.Automation;

/// <summary>Reads working copy state with <c>git</c> (RG-14) and clones missing copies (OQ-34).</summary>
public sealed partial class GitInspector : IGitInspector
{
    public bool Exists(string path) => Directory.Exists(Path.Combine(path, ".git")) || File.Exists(Path.Combine(path, ".git"));

    public bool IsDirty(string path)
    {
        var (exitCode, output) = Run(path, "status", "--porcelain");
        return exitCode != 0 || !string.IsNullOrWhiteSpace(output);
    }

    public void Clone(string remote, string path)
    {
        if (string.IsNullOrWhiteSpace(remote))
        {
            throw new InvalidOperationException($"No remote repository URL to clone into {path}.");
        }

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var (exitCode, output) = Run(Path.GetDirectoryName(Path.GetFullPath(path))!, CloneArguments(remote, path));
        if (exitCode != 0)
        {
            // The remote and git's output can both quote a URL with credentials (security review L4).
            throw new InvalidOperationException(
                $"git clone {Credentials.MaskInText(remote)} failed: {Credentials.MaskInText(output)}");
        }
    }

    /// <summary>
    /// The arguments that clone <paramref name="remote"/> into <paramref name="path"/>. <c>--end-of-options</c> keeps a
    /// stored remote read from a working copy's origin from being taken as an option (security review L1).
    /// </summary>
    public static string[] CloneArguments(string remote, string path) => ["clone", "--end-of-options", remote, path];

    public string? CurrentBranch(string path)
    {
        var (exitCode, output) = Run(path, "symbolic-ref", "--quiet", "--short", "HEAD");
        return exitCode == 0 && !string.IsNullOrWhiteSpace(output) ? output.Trim() : null;
    }

    public string DefaultBranch(string path)
    {
        var (exitCode, output) = Run(path, "symbolic-ref", "--quiet", "--short", "refs/remotes/origin/HEAD");
        if (exitCode == 0 && output.Trim().StartsWith("origin/", StringComparison.Ordinal))
        {
            return output.Trim()["origin/".Length..];
        }

        foreach (var candidate in new[] { "main", "master" })
        {
            if (Run(path, "rev-parse", "--verify", "--quiet", "refs/heads/" + candidate).ExitCode == 0)
            {
                return candidate;
            }
        }

        return "main";
    }

    /// <summary>
    /// Switches the copy to <paramref name="baseBranch"/> and fast-forwards it, then proves the result: success needs the
    /// pull to exit 0, HEAD to equal its upstream, the branch to be the base branch and the tree to be clean. A repository
    /// with no remote at all (local-only) skips the upstream check, so it is not quarantined forever. Outcomes are read
    /// from exit codes and plumbing, never from git's message text. Nothing destructive runs: no reset, clean or force.
    /// </summary>
    public GitSyncResult ResetToBase(string path, string baseBranch)
    {
        if (!Exists(path))
        {
            return new GitSyncResult(GitSyncOutcome.Missing, null, $"{path} is not a git working copy.");
        }

        var (statusExit, statusOutput) = Run(path, "status", "--porcelain");
        if (statusExit != 0)
        {
            return new GitSyncResult(GitSyncOutcome.CheckoutFailed, CurrentBranch(path), statusOutput.Trim());
        }

        if (!string.IsNullOrWhiteSpace(statusOutput))
        {
            return new GitSyncResult(GitSyncOutcome.Dirty, CurrentBranch(path), statusOutput.Trim());
        }

        if (baseBranch.Length == 0 || baseBranch.StartsWith('-'))
        {
            return new GitSyncResult(GitSyncOutcome.CheckoutFailed, CurrentBranch(path), $"\"{baseBranch}\" is not a valid base branch name; set Git.BaseBranch in Settings.");
        }

        // The trailing "--" makes git read the name only as a branch, never as a pathspec.
        var (checkoutExit, checkoutOutput) = Run(path, "checkout", baseBranch, "--");
        if (checkoutExit != 0)
        {
            return new GitSyncResult(GitSyncOutcome.CheckoutFailed, CurrentBranch(path), checkoutOutput.Trim());
        }

        if (!HasRemote(path))
        {
            return Confirm(path, baseBranch, checkoutOutput);
        }

        if (Run(path, "rev-parse", "--abbrev-ref", "--symbolic-full-name", "@{u}").ExitCode != 0)
        {
            return new GitSyncResult(GitSyncOutcome.NoUpstream, baseBranch, $"{baseBranch} has no upstream branch.");
        }

        var (pullExit, pullOutput) = Run(path, PullTimeout, NetworkEnvironment(Environment.GetEnvironmentVariable),
            "-c", "pull.rebase=false", "pull", "--ff-only");
        var (ahead, behind) = AheadBehind(path) ?? (0, 0);
        if (pullExit != 0)
        {
            if (ahead > 0 && behind > 0)
            {
                // The counts are as of the last successful fetch, so the failed pull may be a network or credentials problem.
                return new GitSyncResult(GitSyncOutcome.Diverged, baseBranch,
                    $"{pullOutput.Trim()} The pull itself failed, so if the branch is already reconciled, check the network and Git credentials.");
            }

            return new GitSyncResult(GitSyncOutcome.PullFailed, baseBranch, pullOutput.Trim());
        }

        if (ahead > 0 || behind > 0)
        {
            return new GitSyncResult(GitSyncOutcome.Diverged, baseBranch,
                $"{baseBranch} is {ahead} commit(s) ahead of and {behind} behind its upstream after the pull.");
        }

        return Confirm(path, baseBranch, pullOutput);
    }

    /// <summary>
    /// Fast-forwards the current branch from its upstream. Every check that needs no network runs first, so a dirty,
    /// detached or untracked copy is refused before anything is fetched. Outcomes come from exit codes and plumbing,
    /// never from git's message text. Only <c>fetch</c> and <c>merge --ff-only</c> run: no checkout, reset, clean,
    /// stash or force.
    /// </summary>
    public GitFastForwardResult FastForward(string path)
    {
        if (!Exists(path))
        {
            return new GitFastForwardResult(GitFastForwardOutcome.Missing, null, $"{path} is not a git working copy.");
        }

        var (statusExit, statusOutput) = Run(path, "status", "--porcelain");
        if (statusExit != 0)
        {
            return new GitFastForwardResult(GitFastForwardOutcome.Failed, null, statusOutput.Trim());
        }

        var branch = CurrentBranch(path);
        if (!string.IsNullOrWhiteSpace(statusOutput))
        {
            return new GitFastForwardResult(GitFastForwardOutcome.Dirty, branch, statusOutput.Trim());
        }

        if (branch is null)
        {
            return new GitFastForwardResult(GitFastForwardOutcome.Detached, null, $"{path} is on a detached HEAD.");
        }

        if (Run(path, "rev-parse", "--abbrev-ref", "--symbolic-full-name", "@{u}").ExitCode != 0)
        {
            return new GitFastForwardResult(GitFastForwardOutcome.NoUpstream, branch, $"{branch} has no upstream branch.");
        }

        var remote = Run(path, "config", "--get", $"branch.{branch}.remote").Output.Trim();
        var merge = Run(path, "config", "--get", $"branch.{branch}.merge").Output.Trim();
        if (remote.Length > 0 && remote != "." && merge.Length > 0)
        {
            // Fetches only the upstream branch; this may move its remote-tracking ref, never a local branch (AN-17).
            var (fetchExit, fetchOutput) = Run(path, PullTimeout, NetworkEnvironment(Environment.GetEnvironmentVariable), FetchArguments(remote, merge));
            if (fetchExit != 0)
            {
                return new GitFastForwardResult(GitFastForwardOutcome.FetchFailed, branch, StripCredentials(fetchOutput.Trim()));
            }
        }

        if (AheadBehind(path) is not var (ahead, behind))
        {
            return new GitFastForwardResult(GitFastForwardOutcome.Failed, branch, $"Could not compare {branch} with its upstream.");
        }

        if (ahead > 0 && behind > 0)
        {
            return new GitFastForwardResult(GitFastForwardOutcome.Diverged, branch,
                $"{branch} is {ahead} commit(s) ahead of and {behind} behind its upstream.");
        }

        if (behind == 0)
        {
            var note = ahead > 0 ? $" It has {ahead} commit(s) its upstream does not have yet." : "";
            return new GitFastForwardResult(GitFastForwardOutcome.UpToDate, branch, $"Already up to date.{note}");
        }

        // The upstream was fetched above (or is a local branch), so the fast-forward is local: no second fetch can
        // outlast the client or bring in commits the divergence check never saw (S2).
        var (pullExit, pullOutput) = Run(path, "merge", "--ff-only", "@{u}");
        pullOutput = StripCredentials(pullOutput.Trim());
        if (pullExit != 0)
        {
            return AheadBehind(path) is var (aheadAfter, behindAfter) && aheadAfter > 0 && behindAfter > 0
                ? new GitFastForwardResult(GitFastForwardOutcome.Diverged, branch, pullOutput)
                : new GitFastForwardResult(GitFastForwardOutcome.PullFailed, branch, pullOutput);
        }

        return new GitFastForwardResult(GitFastForwardOutcome.Updated, branch, pullOutput);
    }

    /// <summary>Branch, upstream, ahead/behind and dirty count from one <c>git status --porcelain=v2 --branch</c>, without taking locks.</summary>
    public GitStatusSummary Status(string path)
    {
        var (exitCode, output) = Run(path, null, ReadOnlyEnvironment, "status", "--porcelain=v2", "--branch");
        if (exitCode != 0)
        {
            throw new InvalidOperationException($"git status failed in {path}: {output.Trim()}");
        }

        string? branch = null;
        string? upstream = null;
        var detached = false;
        int ahead = 0, behind = 0, dirty = 0;
        foreach (var line in output.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            if (line.StartsWith("# branch.head ", StringComparison.Ordinal))
            {
                var head = line["# branch.head ".Length..].Trim();
                detached = head == "(detached)";
                branch = detached ? null : head;
            }
            else if (line.StartsWith("# branch.upstream ", StringComparison.Ordinal))
            {
                upstream = line["# branch.upstream ".Length..].Trim();
            }
            else if (line.StartsWith("# branch.ab ", StringComparison.Ordinal))
            {
                var parts = line["# branch.ab ".Length..].Trim().Split(' ');
                ahead = int.Parse(parts[0].TrimStart('+'), System.Globalization.CultureInfo.InvariantCulture);
                behind = int.Parse(parts[1].TrimStart('-'), System.Globalization.CultureInfo.InvariantCulture);
            }
            else if (!line.StartsWith('#'))
            {
                dirty++;
            }
        }

        return new GitStatusSummary(branch, detached, upstream, ahead, behind, dirty);
    }

    /// <summary>Commits on no remote: ahead of the upstream when there is one, else not on any remote-tracking branch.</summary>
    public int UnpushedCount(string path)
    {
        var hasUpstream = Run(path, null, ReadOnlyEnvironment, "rev-parse", "--abbrev-ref", "--symbolic-full-name", "@{u}").ExitCode == 0;
        var (exitCode, output) = hasUpstream
            ? Run(path, null, ReadOnlyEnvironment, "rev-list", "--count", "@{u}..HEAD")
            : Run(path, null, ReadOnlyEnvironment, "rev-list", "--count", "HEAD", "--not", "--remotes");
        return exitCode == 0 && int.TryParse(output.Trim(), out var count) ? count : 0;
    }

    public bool HasRemote(string path)
    {
        var (exitCode, output) = Run(path, null, ReadOnlyEnvironment, "remote");
        return exitCode == 0 && !string.IsNullOrWhiteSpace(output);
    }

    public Git.RemotesResult Remotes(string path)
    {
        var (exitCode, output) = Run(path, null, ReadOnlyEnvironment, "remote");
        return exitCode != 0
            ? Git.RemotesResult.Failed($"git remote failed in {path}: {output.Trim()}")
            : new Git.RemotesResult(true, output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries), null);
    }

    /// <summary>How long a network command (the pull) may run inside the tick gate before it is killed (D3).</summary>
    public static readonly TimeSpan PullTimeout = TimeSpan.FromSeconds(120);

    /// <summary>
    /// Environment for network git: never prompt for credentials, and run ssh in batch mode unless the operator set their
    /// own <c>GIT_SSH_COMMAND</c> (D3).
    /// </summary>
    internal static Dictionary<string, string> NetworkEnvironment(Func<string, string?> current)
    {
        var environment = new Dictionary<string, string>(StringComparer.Ordinal) { ["GIT_TERMINAL_PROMPT"] = "0" };
        if (string.IsNullOrEmpty(current("GIT_SSH_COMMAND")))
        {
            environment["GIT_SSH_COMMAND"] = "ssh -o BatchMode=yes";
        }

        return environment;
    }

    private static readonly Dictionary<string, string> ReadOnlyEnvironment = new(StringComparer.Ordinal) { ["GIT_OPTIONAL_LOCKS"] = "0" };

    /// <summary>
    /// The arguments that fetch only the upstream branch. <c>--end-of-options</c> keeps a remote name read from
    /// <c>.git/config</c> from being taken as an option (security review finding 2).
    /// </summary>
    public static string[] FetchArguments(string remote, string merge) => ["fetch", "--end-of-options", remote, merge];

    /// <summary>Removes <c>user:password@</c> from URLs in git output before it is returned or logged.</summary>
    public static string StripCredentials(string output) => UrlCredentials().Replace(output, "://***@");

    [System.Text.RegularExpressions.GeneratedRegex(@"://[^/\s@]+@")]
    private static partial System.Text.RegularExpressions.Regex UrlCredentials();

    /// <summary>Commits ahead of and behind the upstream; null when git cannot compare them.</summary>
    private (int Ahead, int Behind)? AheadBehind(string path)
    {
        var (exitCode, output) = Run(path, "rev-list", "--left-right", "--count", "HEAD...@{u}");
        var parts = output.Trim().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return exitCode == 0 && parts.Length == 2 && int.TryParse(parts[0], out var ahead) && int.TryParse(parts[1], out var behind)
            ? (ahead, behind)
            : null;
    }

    private GitSyncResult Confirm(string path, string baseBranch, string output)
    {
        var branch = CurrentBranch(path);
        if (branch != baseBranch)
        {
            return new GitSyncResult(GitSyncOutcome.CheckoutFailed, branch, $"The copy is on {branch ?? "a detached HEAD"}, not {baseBranch}.");
        }

        return IsDirty(path)
            ? new GitSyncResult(GitSyncOutcome.Dirty, branch, "The tree has changes after the reset.")
            : new GitSyncResult(GitSyncOutcome.Ok, branch, output.Trim());
    }

    public GitResult AddAll(string path) => Result(Run(path, "add", "-A"));

    public bool HasStagedChanges(string path) => Run(path, "diff", "--cached", "--quiet").ExitCode != 0;

    public GitResult Commit(string path, string message) => Result(Run(path, "commit", "-m", message));

    public GitResult PushWithUpstream(string path, string branch) => Result(Run(path, "push", "-u", "origin", branch));

    private static GitResult Result((int ExitCode, string Output) run) => new(run.ExitCode == 0, run.Output);

    private static (int ExitCode, string Output) Run(string workingDirectory, params string[] arguments) =>
        Run(workingDirectory, null, null, arguments);

    /// <summary>
    /// Runs git with optional environment overrides. With a timeout, a command still running when it expires is killed
    /// with its whole process tree and reported as failed. Standard input is closed so git never waits on it.
    /// </summary>
    internal static (int ExitCode, string Output) Run(
        string workingDirectory, TimeSpan? timeout, IReadOnlyDictionary<string, string>? environment, params string[] arguments)
    {
        if (!Directory.Exists(workingDirectory))
        {
            return (-1, $"{workingDirectory} does not exist.");
        }

        var info = new ProcessStartInfo("git")
        {
            WorkingDirectory = workingDirectory,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach (var argument in arguments)
        {
            info.ArgumentList.Add(argument);
        }

        foreach (var (name, value) in environment ?? new Dictionary<string, string>())
        {
            info.Environment[name] = value;
        }

        using var process = Process.Start(info) ?? throw new InvalidOperationException("Could not start git.");
        process.StandardInput.Close();
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        if (timeout is TimeSpan limit && !process.WaitForExit(limit))
        {
            try
            {
                process.Kill(entireProcessTree: true);
            }
            catch (InvalidOperationException)
            {
                // It exited between the wait and the kill.
            }

            process.WaitForExit(5000);
            var partial = Task.WaitAll([output, error], 5000) ? output.Result + error.Result : "";
            return (-1, $"git {string.Join(' ', arguments)} timed out after {limit.TotalSeconds:0.#} s and was stopped. {partial}".Trim());
        }

        process.WaitForExit();
        return (process.ExitCode, output.Result + error.Result);
    }
}
