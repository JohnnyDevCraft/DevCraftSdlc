using System.Text.RegularExpressions;
using DevCraft.Core.Automation;

namespace DevCraft.Core.Git;

/// <summary>
/// <see cref="ILocalGit"/> on real Git: argument lists, closed standard input, optional locks off for reads, prompts off.
/// </summary>
public sealed partial class LocalGit : ILocalGit
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(60);

    /// <summary>The origin read's own limit: a copy on a stalled volume must not hold up a tick or a rescan (WI-151 AN-05).</summary>
    public static readonly TimeSpan DefaultOriginTimeout = TimeSpan.FromSeconds(10);

    private readonly TimeSpan _originTimeout;
    private readonly Func<string, TimeSpan, string[], (int ExitCode, string Output)> _originRunner;

    public LocalGit()
        : this(DefaultOriginTimeout)
    {
    }

    /// <param name="originTimeout">The limit for each of the two origin reads.</param>
    /// <param name="originRunner">Runs Git for the origin reads; tests replace it to count processes.</param>
    public LocalGit(TimeSpan originTimeout, Func<string, TimeSpan, string[], (int ExitCode, string Output)>? originRunner = null)
    {
        _originTimeout = originTimeout;
        _originRunner = originRunner ?? ((path, timeout, arguments) => GitInspector.Run(path, timeout, ReadEnvironment, arguments));
    }

    private static readonly Dictionary<string, string> ReadEnvironment = new()
    {
        ["GIT_OPTIONAL_LOCKS"] = "0",
        ["GIT_TERMINAL_PROMPT"] = "0",
    };

    private static readonly Dictionary<string, string> WriteEnvironment = new() { ["GIT_TERMINAL_PROMPT"] = "0" };

    public RemotesResult Remotes(string path)
    {
        var (exit, output) = Read(path, "remote");
        if (exit != 0)
        {
            return RemotesResult.Failed($"git remote failed in {path}: {output.Trim()}");
        }

        return new RemotesResult(true, [.. Lines(output)], null);
    }

    public OriginResult Origin(string path)
    {
        if (!System.IO.Path.IsPathRooted(path) || !Directory.Exists(path))
        {
            return OriginResult.Unavailable("The working copy folder does not exist.");
        }

        // Two reads, so nothing depends on Git's exit code or (localized) message for a missing remote (WI-151 TEST-002).
        var (listed, names) = _originRunner(path, _originTimeout, ["remote"]);
        if (listed != 0)
        {
            return OriginResult.Unavailable("Git could not read the repository's remotes.");
        }

        if (!Lines(names).Contains("origin", StringComparer.Ordinal))
        {
            return OriginResult.NoOrigin;
        }

        var (read, url) = _originRunner(path, _originTimeout, ["remote", "get-url", "origin"]);
        var first = read == 0 ? Lines(url).FirstOrDefault() : null;
        return first is null ? OriginResult.Unavailable("Git could not read the origin URL.") : OriginResult.Found(first);
    }

    public BaseResult ResolveLocalBase(string path, string? configuredBase)
    {
        var configured = configuredBase?.Trim() ?? "";
        if (configured.Length > 0)
        {
            return BranchExists(path, configured)
                ? BaseResult.Of(configured)
                : BaseResult.Fail($"The base branch {configured} (Git.BaseBranch) does not exist in {path}. Create it, or change Git.BaseBranch; the setting applies to every repository.");
        }

        var main = BranchExists(path, "main");
        var master = BranchExists(path, "master");
        return (main, master) switch
        {
            (true, false) => BaseResult.Of("main"),
            (false, true) => BaseResult.Of("master"),
            (true, true) => BaseResult.Fail($"{path} has both main and master, so DevCraft cannot choose the base branch. Set Git.BaseBranch; the setting applies to every repository."),
            _ => BaseResult.Fail($"{path} has neither main nor master, so DevCraft cannot choose the base branch. Set Git.BaseBranch; the setting applies to every repository."),
        };
    }

    public string? Tip(string path, string reference)
    {
        var (exit, output) = Read(path, "rev-parse", "--verify", "--quiet", reference + "^{commit}");
        return exit == 0 ? output.Trim() : null;
    }

    public string? MergeBase(string path, string left, string right)
    {
        var (exit, output) = Read(path, "merge-base", left, right);
        return exit == 0 ? output.Trim() : null;
    }

    public bool IsAncestor(string path, string ancestor, string descendant) =>
        Read(path, "merge-base", "--is-ancestor", ancestor, descendant).ExitCode == 0;

    public int CommitsAhead(string path, string baseRef, string feature)
    {
        var (exit, output) = Read(path, "rev-list", "--count", $"{baseRef}..{feature}");
        return exit == 0 && int.TryParse(output.Trim(), out var count) ? count : 0;
    }

    public IReadOnlyList<WorktreeEntry> Worktrees(string path)
    {
        var (exit, output) = Read(path, "worktree", "list", "--porcelain");
        if (exit != 0)
        {
            return [];
        }

        List<WorktreeEntry> entries = [];
        string? folder = null;
        string? branch = null;
        foreach (var line in output.Split('\n').Select(l => l.TrimEnd('\r')).Append(""))
        {
            if (line.StartsWith("worktree ", StringComparison.Ordinal))
            {
                folder = line["worktree ".Length..];
            }
            else if (line.StartsWith("branch ", StringComparison.Ordinal))
            {
                branch = line["branch ".Length..].Replace("refs/heads/", "", StringComparison.Ordinal);
            }
            else if (line.Length == 0 && folder is not null)
            {
                entries.Add(new WorktreeEntry(folder, branch));
                folder = null;
                branch = null;
            }
        }

        return entries;
    }

    public MergePreviewResult MergePreview(string path, string baseRef, string feature)
    {
        var (exit, output) = Read(path, "merge-tree", "--write-tree", "--name-only", "--no-messages", baseRef, feature);
        if (exit == 0)
        {
            return new MergePreviewResult(true, [], null, Lines(output).FirstOrDefault());
        }

        if (exit == 1)
        {
            // First line is the tree id; the conflicted paths follow.
            return new MergePreviewResult(false, [.. Lines(output).Skip(1).Distinct()], null);
        }

        return new MergePreviewResult(false, [], $"git merge-tree failed in {path}: {output.Trim()}");
    }

    public Version? GitVersion()
    {
        var (exit, output) = GitInspector.Run(Path.GetTempPath(), Timeout, ReadEnvironment, "--version");
        var match = VersionPattern().Match(output);
        return exit == 0 && match.Success ? Version.Parse(match.Value) : null;
    }

    public GitResult Checkout(string path, string branch) => Write(path, "checkout", branch, "--");

    public GitResult MergeNoFf(string path, string feature, string commit) =>
        Write(path, "merge", "--no-ff", "-m", LocalMerge.CommitMessage(feature), commit);

    public bool OperationInProgress(string path)
    {
        var (exit, output) = Read(path, "rev-parse", "--git-dir");
        if (exit != 0)
        {
            return false;
        }

        var gitDir = output.Trim();
        gitDir = System.IO.Path.IsPathRooted(gitDir) ? gitDir : System.IO.Path.Combine(path, gitDir);
        return new[] { "MERGE_HEAD", "CHERRY_PICK_HEAD", "REVERT_HEAD", "rebase-merge", "rebase-apply" }
            .Any(marker => File.Exists(System.IO.Path.Combine(gitDir, marker)) || Directory.Exists(System.IO.Path.Combine(gitDir, marker)));
    }

    public string? SecondParent(string path, string commit) => Tip(path, commit + "^2");

    public bool HasIdentity(string path) =>
        Read(path, "config", "user.name").ExitCode == 0 && Read(path, "config", "user.email").ExitCode == 0;

    public bool IsClean(string path)
    {
        var (exit, output) = Read(path, "status", "--porcelain");
        return exit == 0 && output.Trim().Length == 0;
    }

    public string? TreeOf(string path, string commit)
    {
        var (exit, output) = Read(path, "rev-parse", "--verify", "--quiet", commit + "^{tree}");
        return exit == 0 ? output.Trim() : null;
    }

    public bool HasTrackedChanges(string path)
    {
        var (exit, output) = Read(path, "status", "--porcelain", "--untracked-files=no");
        return exit != 0 || output.Trim().Length > 0;
    }

    public GitResult AddMergedWorktree(string path, string folder, string tree, string baseCommit, string featureCommit)
    {
        // Plumbing only: no branch moves and no merge hook runs, so the commit holds exactly the given tree (WI-145 A16).
        var commit = Write(path, "-c", "user.name=DevCraft", "-c", "user.email=devcraft@localhost", "-c", "commit.gpgSign=false",
            "commit-tree", tree, "-p", baseCommit, "-p", featureCommit, "-m", "DevCraft validation of a merge");
        return commit.Ok ? Write(path, "worktree", "add", "--detach", folder, Lines(commit.Output).First()) : commit;
    }

    public GitResult RemoveWorktree(string path, string folder)
    {
        // Forced only because build output is left in it; the folder is DevCraft's own and holds no branch.
        var removed = Write(path, "worktree", "remove", "--force", folder);
        Write(path, "worktree", "prune");
        return removed;
    }

    private bool BranchExists(string path, string branch) => Read(path, "show-ref", "--verify", "--quiet", "refs/heads/" + branch).ExitCode == 0;

    private static IEnumerable<string> Lines(string output) =>
        output.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0);

    private static (int ExitCode, string Output) Read(string path, params string[] arguments) =>
        GitInspector.Run(path, Timeout, ReadEnvironment, arguments);

    private static GitResult Write(string path, params string[] arguments)
    {
        var (exit, output) = GitInspector.Run(path, Timeout, WriteEnvironment, arguments);
        return new GitResult(exit == 0, output);
    }

    [GeneratedRegex(@"\d+\.\d+(\.\d+)?")]
    private static partial Regex VersionPattern();
}
