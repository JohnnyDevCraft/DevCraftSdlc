using System.Diagnostics;
using DevCraft.Core.Git;

namespace DevCraft.Core.Tests.LocalGit;

/// <summary>The effective origin, as <c>git remote get-url origin</c> reports it, in three states (WI-151 R2, TEST-001 to TEST-006).</summary>
public sealed class LocalGitOriginTests : IDisposable
{
    private readonly GitSandbox _sandbox = new();
    private readonly Core.Git.LocalGit _git = new();

    public void Dispose() => _sandbox.Dispose();

    [Fact]
    public void OriginFoundForPlainRepository()
    {
        var repo = _sandbox.CreateLocalOnly("plain");
        _sandbox.Must(repo, "remote", "add", "origin", "https://github.com/acme/app.git");

        var origin = _git.Origin(repo);

        Assert.Equal(OriginResultKind.Found, origin.Kind);
        Assert.Equal("https://github.com/acme/app.git", origin.Url);
    }

    [Fact]
    public void NoOriginIsNotUnavailable()
    {
        var repo = _sandbox.CreateLocalOnly("upstream-only");
        _sandbox.Must(repo, "remote", "add", "upstream", "https://github.com/acme/up.git");

        Assert.Equal(OriginResultKind.NoOrigin, _git.Origin(repo).Kind);
        Assert.Equal(OriginResultKind.NoOrigin, _git.Origin(_sandbox.CreateLocalOnly("solo")).Kind);
    }

    [Fact]
    public void ClassificationNeverMatchesGitMessages()
    {
        var source = File.ReadAllText(SourcePath("src", "DevCraft.Core", "Git", "LocalGit.cs"));

        Assert.DoesNotContain("No such remote", source, StringComparison.Ordinal);
    }

    [Fact]
    public void MissingOrCorruptCopyIsUnavailable()
    {
        var missing = Path.Combine(_sandbox.Root, "gone");
        var notRepo = Directory.CreateDirectory(Path.Combine(_sandbox.Root, "plain-folder")).FullName;
        var corrupt = _sandbox.CreateLocalOnly("corrupt");
        File.WriteAllText(Path.Combine(corrupt, ".git", "config"), "[core\n\tbroken = = =\n[[[");

        Assert.Equal(OriginResultKind.Unavailable, _git.Origin(missing).Kind);
        Assert.Equal(OriginResultKind.Unavailable, _git.Origin(notRepo).Kind);
        Assert.Equal(OriginResultKind.Unavailable, _git.Origin(corrupt).Kind);
        Assert.Equal(OriginResultKind.Unavailable, _git.Origin("relative/path").Kind);
        Assert.False(string.IsNullOrWhiteSpace(_git.Origin(missing).Reason));
    }

    [Fact]
    public void MissingFolderStartsNoProcess()
    {
        var git = new CountingLocalGit();

        var origin = git.Origin(Path.Combine(_sandbox.Root, "gone"));

        Assert.Equal(OriginResultKind.Unavailable, origin.Kind);
        Assert.Equal(0, git.Started);
    }

    [Fact]
    public void IncludedConfigAndInsteadOfAreHonoured()
    {
        var included = _sandbox.CreateLocalOnly("included");
        var extra = Path.Combine(_sandbox.Root, "extra.gitconfig");
        File.WriteAllText(extra, "[remote \"origin\"]\n\turl = https://github.com/acme/included.git\n");
        _sandbox.Must(included, "config", "include.path", extra);

        var rewritten = _sandbox.CreateLocalOnly("rewritten");
        _sandbox.Must(rewritten, "remote", "add", "origin", "https://github.com/acme/rewritten.git");
        _sandbox.Must(rewritten, "config", "url.git@github.com:.insteadOf", "https://github.com/");

        Assert.Equal(GetUrl(included), _git.Origin(included).Url);
        Assert.Equal("https://github.com/acme/included.git", _git.Origin(included).Url);
        Assert.Equal(GetUrl(rewritten), _git.Origin(rewritten).Url);
        Assert.Equal("git@github.com:acme/rewritten.git", _git.Origin(rewritten).Url);
    }

    [Fact]
    public void WorktreeReturnsMainOrigin()
    {
        var remote = _sandbox.CreateRemote("wt");
        var clone = _sandbox.Clone(remote, "wt-clone");
        var worktree = Path.Combine(_sandbox.Root, "wt-linked");
        _sandbox.Must(clone, "worktree", "add", "-b", "side", worktree);

        var origin = _git.Origin(worktree);

        Assert.Equal(OriginResultKind.Found, origin.Kind);
        Assert.Equal(remote, origin.Url);
    }

    [Fact]
    public void OriginTimeoutIsUnavailable()
    {
        if (OperatingSystem.IsWindows())
        {
            // A FIFO that blocks a config read needs a Unix file system; xUnit 2 has no runtime skip.
            return;
        }

        var repo = _sandbox.CreateLocalOnly("stalled");
        var fifo = Path.Combine(_sandbox.Root, "stalled.fifo");
        using (var mkfifo = Process.Start("mkfifo", fifo))
        {
            mkfifo.WaitForExit();
        }

        _sandbox.Must(repo, "config", "include.path", fifo);
        var git = new Core.Git.LocalGit(TimeSpan.FromSeconds(1));
        var watch = Stopwatch.StartNew();

        var origin = git.Origin(repo);

        Assert.Equal(OriginResultKind.Unavailable, origin.Kind);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(15), $"Origin took {watch.Elapsed}.");
    }

    private string GetUrl(string repo) => _sandbox.Must(repo, "remote", "get-url", "origin").Trim();

    private static string SourcePath(params string[] parts)
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "DevCraft.slnx")))
        {
            folder = folder.Parent;
        }

        return Path.Combine([folder!.FullName, .. parts]);
    }

    /// <summary>Counts the Git processes a <see cref="Core.Git.LocalGit"/> would start, through its runner seam.</summary>
    private sealed class CountingLocalGit
    {
        public int Started { get; private set; }

        public OriginResult Origin(string path) =>
            new Core.Git.LocalGit(TimeSpan.FromSeconds(10), (folder, timeout, arguments) =>
            {
                Started++;
                return (0, "");
            }).Origin(path);
    }
}
