using DevCraft.Core.Automation;

namespace DevCraft.Service.Tests;

/// <summary>
/// The real git inspector, except that <see cref="ResetToBase"/> waits for <see cref="Release"/> once <see cref="Armed"/>,
/// so a test can hold a reset in flight and watch what the loop does meanwhile.
/// </summary>
public sealed class GatedGitInspector : IGitInspector
{
    private readonly GitInspector _inner = new();

    public bool Armed { get; set; }

    public ManualResetEventSlim Entered { get; } = new();

    public ManualResetEventSlim Release { get; } = new();

    public bool Exists(string path) => _inner.Exists(path);
    /// <summary>With <see cref="Armed"/>, <see cref="IsDirty"/> (which the allocator's availability check calls) waits too.</summary>
    public bool GateIsDirty { get; set; }

    public bool IsDirty(string path)
    {
        if (Armed && GateIsDirty)
        {
            Entered.Set();
            Release.Wait(TimeSpan.FromSeconds(30));
        }

        return _inner.IsDirty(path);
    }
    public void Clone(string remote, string path) => _inner.Clone(remote, path);
    public string? CurrentBranch(string path) => _inner.CurrentBranch(path);
    public string DefaultBranch(string path) => _inner.DefaultBranch(path);
    public string? HeadCommit(string path) => _inner.HeadCommit(path);
    public GitPrepareResult PrepareBranch(string path, string branch, string commit) => _inner.PrepareBranch(path, branch, commit);
    public GitStatusSummary Status(string path) => _inner.Status(path);
    public int UnpushedCount(string path) => _inner.UnpushedCount(path);
    public bool HasRemote(string path) => _inner.HasRemote(path);
    public Core.Git.RemotesResult Remotes(string path) => _inner.Remotes(path);
    public GitResult AddAll(string path) => _inner.AddAll(path);
    public bool HasStagedChanges(string path) => _inner.HasStagedChanges(path);
    public GitResult Commit(string path, string message) => _inner.Commit(path, message);
    public GitResult PushWithUpstream(string path, string branch) => _inner.PushWithUpstream(path, branch);

    public GitSyncResult ResetToBase(string path, string baseBranch)
    {
        if (Armed)
        {
            Entered.Set();
            Release.Wait(TimeSpan.FromSeconds(30));
        }

        return _inner.ResetToBase(path, baseBranch);
    }

    /// <summary>Held the same way as <see cref="ResetToBase"/>, so a test can watch an update from remote in flight.</summary>
    public GitFastForwardResult FastForward(string path)
    {
        if (Armed)
        {
            Entered.Set();
            Release.Wait(TimeSpan.FromSeconds(30));
        }

        return _inner.FastForward(path);
    }
}
