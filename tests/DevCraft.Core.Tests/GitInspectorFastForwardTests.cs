using DevCraft.Core.Automation;

namespace DevCraft.Core.Tests;

/// <summary>Update from remote (R4.6) against real Git: one fetch, a local fast-forward, and safe argument handling.</summary>
public class GitInspectorFastForwardTests
{
    private readonly GitInspector _git = new();

    [Fact]
    public void BehindCopyIsFetchedOnceThenFastForwardedLocally()
    {
        using var sandbox = new GitSandbox();
        var remote = sandbox.CreateRemote();
        var copy = sandbox.Clone(remote, "copy");
        var remoteHead = sandbox.AdvanceRemote(remote);
        var counter = Path.Combine(sandbox.Root, "fetches.txt");
        sandbox.Must(copy, "config", "remote.origin.uploadpack", $"f() {{ echo x >> '{counter.Replace('\\', '/')}'; git upload-pack \"$@\"; }}; f");

        var result = _git.FastForward(copy);

        Assert.Equal(GitFastForwardOutcome.Updated, result.Outcome);
        Assert.Equal(remoteHead, sandbox.Head(copy));
        Assert.Single(File.ReadAllLines(counter));
    }

    [Fact]
    public void FetchArgumentsEndOptionsBeforeTheRemoteName()
    {
        Assert.Equal(["fetch", "--end-of-options", "--upload-pack=touch pwned", "refs/heads/main"],
            GitInspector.FetchArguments("--upload-pack=touch pwned", "refs/heads/main"));
    }

    [Fact]
    public void UnreadableAheadBehindIsFailedNotUpToDate()
    {
        using var sandbox = new GitSandbox();
        var copy = sandbox.CreateLocalOnly("local");
        var tree = sandbox.Must(copy, "rev-parse", "HEAD^{tree}").Trim();
        sandbox.Must(copy, "tag", "treetag", tree);
        sandbox.Must(copy, "config", "branch.main.remote", ".");
        sandbox.Must(copy, "config", "branch.main.merge", "refs/tags/treetag");

        var result = _git.FastForward(copy);

        Assert.Equal(GitFastForwardOutcome.Failed, result.Outcome);
    }

    [Theory]
    [InlineData("fatal: unable to access 'https://john:ghp_secret@github.com/x/y.git/': 403", "https://***@github.com/x/y.git/")]
    [InlineData("From https://token@host/r\n * branch main", "https://***@host/r")]
    public void CredentialsInGitOutputAreRemoved(string output, string expected)
    {
        var cleaned = GitInspector.StripCredentials(output);

        Assert.Contains(expected, cleaned, StringComparison.Ordinal);
        Assert.DoesNotContain("ghp_secret", cleaned, StringComparison.Ordinal);
        Assert.DoesNotContain("token@", cleaned, StringComparison.Ordinal);
    }
}
