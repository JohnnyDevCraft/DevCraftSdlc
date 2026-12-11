using DevCraft.Core.Git;

namespace DevCraft.Core.Tests.LocalGit;

/// <summary>Remote detection and strict base resolution for local-only repositories (WI-143 R6.1, R6.3, R6.4, TEST-072 to TEST-079).</summary>
public sealed class LocalGitTests : IDisposable
{
    private readonly GitSandbox _sandbox = new();
    private readonly Core.Git.LocalGit _git = new();

    public void Dispose() => _sandbox.Dispose();

    [Fact]
    public void RemotesEmptyForLocalOnly()
    {
        var repo = _sandbox.CreateLocalOnly("solo");

        var remotes = _git.Remotes(repo);

        Assert.True(remotes.Ok);
        Assert.Empty(remotes.Names);
        Assert.True(remotes.LocalOnly);
    }

    [Fact]
    public void RemotesListsNonOriginRemote()
    {
        var repo = _sandbox.CreateLocalOnly("solo");
        _sandbox.Must(repo, "remote", "add", "upstream", "https://example.test/upstream.git");

        var remotes = _git.Remotes(repo);

        Assert.True(remotes.Ok);
        Assert.Equal(["upstream"], remotes.Names);
        Assert.False(remotes.LocalOnly);
    }

    [Fact]
    public void GitFailureIsErrorNotLocalOnly()
    {
        var folder = Directory.CreateDirectory(Path.Combine(_sandbox.Root, "not-a-repo")).FullName;

        var remotes = _git.Remotes(folder);

        Assert.False(remotes.Ok);
        Assert.False(remotes.LocalOnly);
        Assert.False(string.IsNullOrWhiteSpace(remotes.Error));
    }

    [Fact]
    public void ResolveBaseMain() => Assert.Equal("main", _git.ResolveLocalBase(_sandbox.CreateLocalOnly("m", "main"), "").Branch);

    [Fact]
    public void ResolveBaseMaster() => Assert.Equal("master", _git.ResolveLocalBase(_sandbox.CreateLocalOnly("m", "master"), null).Branch);

    [Fact]
    public void ResolveBaseMissingIsActionableError()
    {
        var repo = _sandbox.CreateLocalOnly("trunk", "trunk");

        var result = _git.ResolveLocalBase(repo, "");

        Assert.Null(result.Branch);
        Assert.Contains(repo, result.Error);
        Assert.Contains("Git.BaseBranch", result.Error);
        Assert.Contains("every repository", result.Error);
    }

    [Fact]
    public void ResolveBaseAmbiguousIsActionableError()
    {
        var repo = _sandbox.CreateLocalOnly("both", "main");
        _sandbox.Must(repo, "branch", "master");

        var result = _git.ResolveLocalBase(repo, "");

        Assert.Null(result.Branch);
        Assert.Contains("both main and master", result.Error);
        Assert.Contains("Git.BaseBranch", result.Error);
    }

    [Fact]
    public void ConfiguredBaseWins()
    {
        var repo = _sandbox.CreateLocalOnly("both", "main");
        _sandbox.Must(repo, "branch", "develop");
        _sandbox.Must(repo, "branch", "master");

        Assert.Equal("develop", _git.ResolveLocalBase(repo, "develop").Branch);
        Assert.Contains("develop2", _git.ResolveLocalBase(repo, "develop2").Error);
    }

    [Fact]
    public void TipAncestorAndCountReadTheBranches()
    {
        var repo = _sandbox.CreateLocalOnly("solo");
        var baseTip = _sandbox.Head(repo);
        _sandbox.Must(repo, "checkout", "-b", "feature/x");
        _sandbox.Commit(repo, "a.txt", "a\n", "Feature work");

        Assert.Equal(baseTip, _git.Tip(repo, "main"));
        Assert.Null(_git.Tip(repo, "nope"));
        Assert.True(_git.IsAncestor(repo, "main", "feature/x"));
        Assert.False(_git.IsAncestor(repo, "feature/x", "main"));
        Assert.Equal(1, _git.CommitsAhead(repo, "main", "feature/x"));
    }
}
