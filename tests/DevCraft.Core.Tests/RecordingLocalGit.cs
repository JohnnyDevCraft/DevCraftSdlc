namespace DevCraft.Core.Tests;

/// <summary>A remote-backed <see cref="FakeLocalGit"/> that records which reads were made, by name.</summary>
public sealed class RecordingLocalGit : Core.Git.ILocalGit
{
    private readonly FakeLocalGit _inner = new();

    /// <summary>The inner fake, so a test can give copies an origin.</summary>
    public FakeLocalGit Inner => _inner;

    public List<string> Calls { get; } = [];

    public Core.Git.RemotesResult Remotes(string path) { Calls.Add("Remotes " + path); return _inner.Remotes(path); }

    public Core.Git.OriginResult Origin(string path) { Calls.Add("Origin " + path); return _inner.Origin(path); }

    public Core.Git.BaseResult ResolveLocalBase(string path, string? configuredBase) { Calls.Add("ResolveLocalBase"); return _inner.ResolveLocalBase(path, configuredBase); }

    public string? Tip(string path, string reference) { Calls.Add("Tip " + reference); return _inner.Tip(path, reference); }

    public string? MergeBase(string path, string left, string right) { Calls.Add("MergeBase"); return null; }

    public bool IsAncestor(string path, string ancestor, string descendant) { Calls.Add("IsAncestor"); return false; }

    public int CommitsAhead(string path, string baseRef, string feature) { Calls.Add("CommitsAhead"); return 0; }

    public IReadOnlyList<Core.Git.WorktreeEntry> Worktrees(string path) { Calls.Add("Worktrees"); return []; }

    public Core.Git.MergePreviewResult MergePreview(string path, string baseRef, string feature) { Calls.Add("MergePreview"); return _inner.MergePreview(path, baseRef, feature); }

    public Version? GitVersion() => _inner.GitVersion();

    public Core.Automation.GitResult Checkout(string path, string branch) { Calls.Add("Checkout " + branch); return _inner.Checkout(path, branch); }

    public Core.Automation.GitResult MergeNoFf(string path, string feature, string commit) { Calls.Add("MergeNoFf " + feature); return _inner.MergeNoFf(path, feature, commit); }

    public bool OperationInProgress(string path) { Calls.Add("OperationInProgress"); return false; }

    public string? SecondParent(string path, string commit) { Calls.Add("SecondParent"); return null; }

    public bool HasIdentity(string path) => true;

    public bool IsClean(string path) { Calls.Add("IsClean"); return true; }

    public string? TreeOf(string path, string commit) => null;

    public bool HasTrackedChanges(string path) => false;

    public Core.Automation.GitResult AddMergedWorktree(string path, string folder, string tree, string baseCommit, string featureCommit) => new(false, "A fake does not write.");

    public Core.Automation.GitResult RemoveWorktree(string path, string folder) => new(false, "A fake does not write.");
}
