using DevCraft.Core.Automation;

namespace DevCraft.Core.Tests;

/// <summary>The verified reset primitive and read helpers against real Git (Spec A, Req 1-5 and 14).</summary>
public class GitInspectorResetTests
{
    private readonly GitInspector _git = new();

    [Fact]
    public void ResetToBase_InSync_IsOkAndChangesNothing()
    {
        using var sandbox = new GitSandbox();
        var copy = sandbox.Clone(sandbox.CreateRemote(), "copy");
        var head = sandbox.Head(copy);

        var first = _git.ResetToBase(copy, "main");
        var second = _git.ResetToBase(copy, "main");

        Assert.Equal(GitSyncOutcome.Ok, first.Outcome);
        Assert.Equal(GitSyncOutcome.Ok, second.Outcome);
        Assert.Equal(head, sandbox.Head(copy));
    }

    [Fact]
    public void ResetToBase_FromFeatureBranchBehind_FastForwardsBase()
    {
        using var sandbox = new GitSandbox();
        var remote = sandbox.CreateRemote();
        var copy = sandbox.Clone(remote, "copy");
        sandbox.Must(copy, "checkout", "-b", "john/feature/x");
        sandbox.Commit(copy, "work.txt", "work\n", "Feature work");
        sandbox.Must(copy, "push", "-u", "origin", "john/feature/x");
        var remoteHead = sandbox.AdvanceRemote(remote);

        var result = _git.ResetToBase(copy, "main");

        Assert.Equal(GitSyncOutcome.Ok, result.Outcome);
        Assert.Equal("main", sandbox.Branch(copy));
        Assert.Equal(remoteHead, sandbox.Head(copy));
        Assert.Equal(sandbox.Upstream(copy), sandbox.Head(copy));
    }

    [Fact]
    public void ResetToBase_BaseAheadOfUpstream_IsDiverged()
    {
        using var sandbox = new GitSandbox();
        var copy = sandbox.Clone(sandbox.CreateRemote(), "copy");
        sandbox.Commit(copy, "local.txt", "local\n", "Local-only commit on main");

        var result = _git.ResetToBase(copy, "main");

        Assert.Equal(GitSyncOutcome.Diverged, result.Outcome);
        Assert.False(result.Succeeded);
    }

    [Fact]
    public void ResetToBase_Diverged_IsDivergedAndKeepsLocalCommits()
    {
        using var sandbox = new GitSandbox();
        var remote = sandbox.CreateRemote();
        var copy = sandbox.Clone(remote, "copy");
        sandbox.Commit(copy, "local.txt", "local\n", "Local-only commit on main");
        var local = sandbox.Head(copy);
        sandbox.AdvanceRemote(remote);

        var result = _git.ResetToBase(copy, "main");

        Assert.Equal(GitSyncOutcome.Diverged, result.Outcome);
        Assert.Equal(local, sandbox.Head(copy));
    }

    [Fact]
    public void ResetToBase_NoUpstreamWithRemote_IsNoUpstream()
    {
        using var sandbox = new GitSandbox();
        var copy = sandbox.Clone(sandbox.CreateRemote(), "copy");
        sandbox.Must(copy, "branch", "--unset-upstream");
        var remoteBefore = sandbox.Must(copy, "rev-parse", "origin/main").Trim();

        var result = _git.ResetToBase(copy, "main");

        Assert.Equal(GitSyncOutcome.NoUpstream, result.Outcome);
        Assert.Equal(remoteBefore, sandbox.Must(copy, "rev-parse", "origin/main").Trim());
    }

    [Fact]
    public void ResetToBase_RemoteUnreachable_IsPullFailed()
    {
        using var sandbox = new GitSandbox();
        var copy = sandbox.Clone(sandbox.CreateRemote(), "copy");
        // Point origin at a folder that does not exist; deleting the remote fails on Windows (read-only pack files).
        sandbox.Must(copy, "remote", "set-url", "origin", Path.Combine(sandbox.Root, "gone.git"));

        var result = _git.ResetToBase(copy, "main");

        Assert.Equal(GitSyncOutcome.PullFailed, result.Outcome);
        Assert.False(string.IsNullOrWhiteSpace(result.Output));
    }

    [Fact]
    public void ResetToBase_DivergedAndRemoteUnreachable_MentionsNetwork()
    {
        using var sandbox = new GitSandbox();
        var remote = sandbox.CreateRemote();
        var copy = sandbox.Clone(remote, "copy");
        sandbox.Commit(copy, "local.txt", "local\n", "Local-only commit on main");
        sandbox.AdvanceRemote(remote);
        sandbox.Must(copy, "fetch");
        sandbox.Must(copy, "remote", "set-url", "origin", Path.Combine(sandbox.Root, "gone.git"));

        var result = _git.ResetToBase(copy, "main");

        // The ahead/behind counts are from the last fetch, so the pull failure may be the real cause.
        Assert.Equal(GitSyncOutcome.Diverged, result.Outcome);
        Assert.Contains("network", result.Output);
    }

    [Fact]
    public void ResetToBase_BaseBranchLooksLikeOption_IsCheckoutFailedAndChangesNothing()
    {
        using var sandbox = new GitSandbox();
        var copy = sandbox.Clone(sandbox.CreateRemote(), "copy");
        sandbox.Must(copy, "checkout", "-b", "john/feature/x");

        var result = _git.ResetToBase(copy, "-f");

        Assert.Equal(GitSyncOutcome.CheckoutFailed, result.Outcome);
        Assert.Equal("john/feature/x", sandbox.Branch(copy));
    }

    [Fact]
    public void ResetToBase_Dirty_IsDirtyAndKeepsChanges()
    {
        using var sandbox = new GitSandbox();
        var copy = sandbox.Clone(sandbox.CreateRemote(), "copy");
        sandbox.Must(copy, "checkout", "-b", "john/feature/x");
        File.WriteAllText(Path.Combine(copy, "README.md"), "changed\n");
        File.WriteAllText(Path.Combine(copy, "untracked.txt"), "new\n");

        var result = _git.ResetToBase(copy, "main");

        Assert.Equal(GitSyncOutcome.Dirty, result.Outcome);
        Assert.Equal("changed\n", File.ReadAllText(Path.Combine(copy, "README.md")));
        Assert.True(File.Exists(Path.Combine(copy, "untracked.txt")));
        Assert.Equal("john/feature/x", sandbox.Branch(copy));
    }

    [Fact]
    public void ResetToBase_MissingPath_IsMissing()
    {
        using var sandbox = new GitSandbox();

        var result = _git.ResetToBase(Path.Combine(sandbox.Root, "nowhere"), "main");

        Assert.Equal(GitSyncOutcome.Missing, result.Outcome);
    }

    [Fact]
    public void ResetToBase_BaseBranchAbsent_IsCheckoutFailed()
    {
        using var sandbox = new GitSandbox();
        var copy = sandbox.Clone(sandbox.CreateRemote(), "copy");

        var result = _git.ResetToBase(copy, "release/does-not-exist");

        Assert.Equal(GitSyncOutcome.CheckoutFailed, result.Outcome);
    }

    [Fact]
    public void ResetToBase_LocalOnlyRepo_IsOkWithoutUpstream()
    {
        using var sandbox = new GitSandbox();
        var copy = sandbox.CreateLocalOnly("local");
        sandbox.Must(copy, "checkout", "-b", "john/feature/x");

        var result = _git.ResetToBase(copy, "main");

        Assert.Equal(GitSyncOutcome.Ok, result.Outcome);
        Assert.Equal("main", sandbox.Branch(copy));
    }

    [Fact]
    public void ResetToBase_AfterFixingDivergence_RetrySucceeds()
    {
        using var sandbox = new GitSandbox();
        var copy = sandbox.Clone(sandbox.CreateRemote(), "copy");
        sandbox.Commit(copy, "local.txt", "local\n", "Local-only commit on main");
        var first = _git.ResetToBase(copy, "main");
        sandbox.Must(copy, "push", "origin", "main");

        var second = _git.ResetToBase(copy, "main");

        Assert.Equal(GitSyncOutcome.Diverged, first.Outcome);
        Assert.Equal(GitSyncOutcome.Ok, second.Outcome);
    }

    [Fact]
    public void ResetToBase_MasterAsBase_Works()
    {
        using var sandbox = new GitSandbox();
        var remote = sandbox.CreateRemote(branch: "master");
        var copy = sandbox.Clone(remote, "copy");
        sandbox.Must(copy, "checkout", "-b", "john/feature/x");
        var remoteHead = sandbox.AdvanceRemote(remote, "master");

        var result = _git.ResetToBase(copy, "master");

        Assert.Equal(GitSyncOutcome.Ok, result.Outcome);
        Assert.Equal("master", sandbox.Branch(copy));
        Assert.Equal(remoteHead, sandbox.Head(copy));
    }

    [Fact]
    public void Status_ReportsBranchUpstreamAheadBehindAndDirty()
    {
        using var sandbox = new GitSandbox();
        var remote = sandbox.CreateRemote();
        var copy = sandbox.Clone(remote, "copy");

        var inSync = _git.Status(copy);
        sandbox.Commit(copy, "local.txt", "local\n", "Ahead");
        var ahead = _git.Status(copy);
        sandbox.Must(copy, "checkout", "-b", "john/feature/x");
        var noUpstream = _git.Status(copy);
        sandbox.Must(copy, "checkout", "--detach");
        File.WriteAllText(Path.Combine(copy, "untracked.txt"), "new\n");
        var detached = _git.Status(copy);

        Assert.Equal(new GitStatusSummary("main", false, "origin/main", 0, 0, 0), inSync);
        Assert.Equal(new GitStatusSummary("main", false, "origin/main", 1, 0, 0), ahead);
        Assert.Equal(new GitStatusSummary("john/feature/x", false, null, 0, 0, 0), noUpstream);
        Assert.True(detached.Detached);
        Assert.Null(detached.Branch);
        Assert.Equal(1, detached.DirtyCount);
    }

    [Fact]
    public void UnpushedCount_CountsCommitsOnNoRemote()
    {
        using var sandbox = new GitSandbox();
        var copy = sandbox.Clone(sandbox.CreateRemote(), "copy");

        var pushed = _git.UnpushedCount(copy);
        sandbox.Commit(copy, "a.txt", "a\n", "A");
        sandbox.Commit(copy, "b.txt", "b\n", "B");
        var withUpstream = _git.UnpushedCount(copy);
        sandbox.Must(copy, "checkout", "-b", "john/feature/x");
        sandbox.Commit(copy, "c.txt", "c\n", "C");
        var withoutUpstream = _git.UnpushedCount(copy);

        Assert.Equal(0, pushed);
        Assert.Equal(2, withUpstream);
        Assert.Equal(3, withoutUpstream);
    }

    [Fact]
    public void HasRemote_TrueForCloneFalseForLocalOnly()
    {
        using var sandbox = new GitSandbox();
        var clone = sandbox.Clone(sandbox.CreateRemote(), "copy");
        var local = sandbox.CreateLocalOnly("local");

        Assert.True(_git.HasRemote(clone));
        Assert.False(_git.HasRemote(local));
    }

    [Fact]
    public void Pull_DisablesPromptsAndUsesBatchSsh()
    {
        var environment = GitInspector.NetworkEnvironment(_ => null);

        Assert.Equal("0", environment["GIT_TERMINAL_PROMPT"]);
        Assert.Contains("BatchMode=yes", environment["GIT_SSH_COMMAND"]);
    }

    [Fact]
    public void Pull_KeepsUserSshCommand()
    {
        var environment = GitInspector.NetworkEnvironment(name => name == "GIT_SSH_COMMAND" ? "ssh -i mykey" : null);

        Assert.Equal("0", environment["GIT_TERMINAL_PROMPT"]);
        Assert.False(environment.ContainsKey("GIT_SSH_COMMAND"));
    }

    [Fact]
    public void Run_CommandExceedingTimeout_FailsAndIsKilled()
    {
        using var sandbox = new GitSandbox();
        var started = DateTime.UtcNow;

        var (exitCode, output) = GitInspector.Run(sandbox.Root, TimeSpan.FromMilliseconds(500), null, "-c", "alias.wait=!sleep 30", "wait");

        Assert.NotEqual(0, exitCode);
        Assert.Contains("timed out", output);
        Assert.True(DateTime.UtcNow - started < TimeSpan.FromSeconds(15));
    }
}
