using DevCraft.Core.Automation;
using DevCraft.Core.Git;

namespace DevCraft.Core.Tests.LocalGit;

/// <summary>The real <see cref="Core.Git.LocalGit"/> with a few answers replaced and every write recorded by name.</summary>
public sealed class TweakedLocalGit : ILocalGit
{
    private readonly Core.Git.LocalGit _inner = new();

    public Func<string, bool>? Identity { get; set; }

    public Version? Version { get; set; }

    public List<string> Writes { get; } = [];

    /// <summary>Runs just before the merge, after every check: stands in for a process that moves the branch in between.</summary>
    public Action? BeforeMerge { get; set; }

    public RemotesResult Remotes(string path) => _inner.Remotes(path);

    public OriginResult Origin(string path) => _inner.Origin(path);

    public BaseResult ResolveLocalBase(string path, string? configuredBase) => _inner.ResolveLocalBase(path, configuredBase);

    public string? Tip(string path, string reference) => _inner.Tip(path, reference);

    public string? MergeBase(string path, string left, string right) => _inner.MergeBase(path, left, right);

    public bool IsAncestor(string path, string ancestor, string descendant) => _inner.IsAncestor(path, ancestor, descendant);

    public int CommitsAhead(string path, string baseRef, string feature) => _inner.CommitsAhead(path, baseRef, feature);

    public IReadOnlyList<WorktreeEntry> Worktrees(string path) => _inner.Worktrees(path);

    public MergePreviewResult MergePreview(string path, string baseRef, string feature) => _inner.MergePreview(path, baseRef, feature);

    public Version? GitVersion() => Version ?? _inner.GitVersion();

    public bool IsClean(string path) => _inner.IsClean(path);

    public GitResult Checkout(string path, string branch)
    {
        Writes.Add("checkout " + branch);
        return _inner.Checkout(path, branch);
    }

    public GitResult MergeNoFf(string path, string feature, string commit)
    {
        BeforeMerge?.Invoke();
        Writes.Add($"merge --no-ff {feature} at {commit}");
        return _inner.MergeNoFf(path, feature, commit);
    }

    public bool OperationInProgress(string path) => _inner.OperationInProgress(path);

    public string? SecondParent(string path, string commit) => _inner.SecondParent(path, commit);

    public bool HasIdentity(string path) => Identity?.Invoke(path) ?? _inner.HasIdentity(path);

    public string? TreeOf(string path, string commit) => _inner.TreeOf(path, commit);

    public bool HasTrackedChanges(string path) => _inner.HasTrackedChanges(path);

    public GitResult AddMergedWorktree(string path, string folder, string tree, string baseCommit, string featureCommit)
    {
        Writes.Add("worktree add");
        return _inner.AddMergedWorktree(path, folder, tree, baseCommit, featureCommit);
    }

    public GitResult RemoveWorktree(string path, string folder)
    {
        Writes.Add("worktree remove");
        return _inner.RemoveWorktree(path, folder);
    }
}
