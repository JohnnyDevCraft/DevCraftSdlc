using DevCraft.Core.Automation;
using DevCraft.Core.Domain;
using DevCraft.Core.Git;

namespace DevCraft.Core.Tests.LocalGit;

/// <summary>
/// PR #16 review S3: the board, Feature list and Work Item detail read the local-only label through a short display cache,
/// and closed Features are never probed; push and completion decisions still read Git live (R6.2).
/// </summary>
public sealed class LocalOnlyProbeTests : IDisposable
{
    private readonly TestDirectory _dir = new();

    public void Dispose() => _dir.Dispose();

    private sealed class CountingGit : ILocalGit
    {
        private readonly FakeLocalGit _inner = new() { RemotesAnswer = new RemotesResult(true, [], null) };
        public int RemoteReads { get; private set; }
        public RemotesResult Remotes(string path) { RemoteReads++; return _inner.Remotes(path); }

        public OriginResult Origin(string path) => _inner.Origin(path);
        public BaseResult ResolveLocalBase(string path, string? configuredBase) => _inner.ResolveLocalBase(path, configuredBase);
        public string? Tip(string path, string reference) => null;
        public string? MergeBase(string path, string left, string right) => null;
        public bool IsAncestor(string path, string ancestor, string descendant) => false;
        public int CommitsAhead(string path, string baseRef, string feature) => 0;
        public IReadOnlyList<WorktreeEntry> Worktrees(string path) => [];
        public MergePreviewResult MergePreview(string path, string baseRef, string feature) => new(true, [], null);
        public Version? GitVersion() => new(2, 45);
        public GitResult Checkout(string path, string branch) => new(false, "");
        public GitResult MergeNoFf(string path, string feature, string commit) => new(false, "");
        public bool OperationInProgress(string path) => false;
        public string? SecondParent(string path, string commit) => null;
        public bool HasIdentity(string path) => true;
        public bool IsClean(string path) => true;

        public string? TreeOf(string path, string commit) => null;

        public bool HasTrackedChanges(string path) => false;

        public Core.Automation.GitResult AddMergedWorktree(string path, string folder, string tree, string baseCommit, string featureCommit) => new(false, "");

        public Core.Automation.GitResult RemoveWorktree(string path, string folder) => new(false, "");
    }

    private Feature FeatureIn(FeatureStatus status)
    {
        Directory.CreateDirectory(Path.Combine(_dir.Path, "copy"));
        return new Feature { Status = status, Repo = new Repo { FolderName = "copy", RepoGroup = new RepoGroup { Path = _dir.Path } } };
    }

    [Fact]
    public void DisplayReadsAreCachedUntilTheTtlOrAnInvalidate()
    {
        var git = new CountingGit();
        var now = new DateTime(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);
        var cache = new RemoteDisplayCache(() => now);
        var feature = FeatureIn(FeatureStatus.Implementation);

        Assert.True(LocalOnlyProbe.IsLocalOnly(feature, git, cache));
        Assert.True(LocalOnlyProbe.IsLocalOnly(feature, git, cache));
        Assert.Equal(1, git.RemoteReads);

        now += RemoteDisplayCache.Ttl + TimeSpan.FromSeconds(1);
        Assert.True(LocalOnlyProbe.IsLocalOnly(feature, git, cache));
        Assert.Equal(2, git.RemoteReads);

        cache.Invalidate();
        Assert.True(LocalOnlyProbe.IsLocalOnly(feature, git, cache));
        Assert.Equal(3, git.RemoteReads);
    }

    [Fact]
    public void DecisionsReadGitEveryTime()
    {
        var git = new CountingGit();
        var feature = FeatureIn(FeatureStatus.Approval);

        LocalOnlyProbe.IsLocalOnly(feature, git);
        LocalOnlyProbe.IsLocalOnly(feature, git);

        Assert.Equal(2, git.RemoteReads);
    }

    [Theory]
    [InlineData(FeatureStatus.Complete)]
    [InlineData(FeatureStatus.Canceled)]
    public void ClosedFeaturesAreNeverProbed(FeatureStatus status)
    {
        var git = new CountingGit();

        Assert.False(LocalOnlyProbe.IsLocalOnly(FeatureIn(status), git, new RemoteDisplayCache(() => DateTime.UtcNow)));
        Assert.Equal(0, git.RemoteReads);
    }
}
