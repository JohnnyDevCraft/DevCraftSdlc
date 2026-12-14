using DevCraft.Core.Automation;
using DevCraft.Core.Git;

namespace DevCraft.Core.Tests;

/// <summary>
/// <see cref="ILocalGit"/> for engine tests whose copies are not real repositories: remote-backed by default, so the PR
/// path behaves as before; a test can make the repository local-only or fail the remote read.
/// </summary>
public sealed class FakeLocalGit : ILocalGit
{
    public RemotesResult RemotesAnswer { get; set; } = new(true, ["origin"], null);

    public RemotesResult Remotes(string path) => RemotesAnswer;

    /// <summary>Origins by working copy path; a path not listed has no origin.</summary>
    public Dictionary<string, OriginResult> Origins { get; } = new(StringComparer.Ordinal);

    /// <summary>When set, every origin read throws it (a refresh must survive that, WI-151 R4).</summary>
    public Exception? OriginFailure { get; set; }

    public List<string> OriginReads { get; } = [];

    /// <summary>Runs on every origin read, so a test can check what existed at that moment.</summary>
    public Action<string>? OnOrigin { get; set; }

    public OriginResult Origin(string path)
    {
        OriginReads.Add(path);
        OnOrigin?.Invoke(path);
        if (OriginFailure is not null)
        {
            throw OriginFailure;
        }

        return Origins.TryGetValue(path, out var origin) ? origin : OriginResult.NoOrigin;
    }

    public BaseResult ResolveLocalBase(string path, string? configuredBase) => BaseResult.Of(string.IsNullOrWhiteSpace(configuredBase) ? "main" : configuredBase);

    public string? Tip(string path, string reference) => null;

    public string? MergeBase(string path, string left, string right) => null;

    public bool IsAncestor(string path, string ancestor, string descendant) => false;

    public int CommitsAhead(string path, string baseRef, string feature) => 0;

    public IReadOnlyList<WorktreeEntry> Worktrees(string path) => [];

    public MergePreviewResult MergePreview(string path, string baseRef, string feature) => new(true, [], null);

    public Version? GitVersion() => new(2, 45);

    public GitResult Checkout(string path, string branch) => new(false, "FakeLocalGit does not write.");

    public GitResult MergeNoFf(string path, string feature, string commit) => new(false, "FakeLocalGit does not write.");

    public bool OperationInProgress(string path) => false;

    public string? SecondParent(string path, string commit) => null;

    public bool HasIdentity(string path) => true;

    public bool IsClean(string path) => true;

    public string? TreeOf(string path, string commit) => null;

    public bool HasTrackedChanges(string path) => false;

    public GitResult AddMergedWorktree(string path, string folder, string tree, string baseCommit, string featureCommit) => new(false, "A fake does not write.");

    public GitResult RemoveWorktree(string path, string folder) => new(false, "A fake does not write.");
}
