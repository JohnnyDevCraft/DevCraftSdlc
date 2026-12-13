using DevCraft.Core.Automation;

namespace DevCraft.Core.Tests.AutoMerge;

/// <summary>TEST-308 (WI-145 R12) with real Git: a review copy is put on the exact commit, or refused unchanged.</summary>
public sealed class PrepareBranchTests : IDisposable
{
    private readonly GitSandbox _sandbox = new();
    private readonly GitInspector _git = new();
    private readonly string _author, _copy;

    public PrepareBranchTests()
    {
        var remote = _sandbox.CreateRemote();
        _author = _sandbox.Clone(remote, "author");
        _copy = _sandbox.Clone(remote, "copy");
        _sandbox.Must(_author, "checkout", "-b", "feature/x");
        _sandbox.Commit(_author, "a.txt", "a\n", "Work");
        _sandbox.Must(_author, "push", "-u", "origin", "feature/x");
    }

    public void Dispose() => _sandbox.Dispose();

    [Fact]
    public void SwitchesToTheBranchAndFollowsIt()
    {
        Assert.True(_git.PrepareBranch(_copy, "feature/x", _sandbox.Head(_author)).Ok);
        Assert.Equal(_sandbox.Head(_author), _git.HeadCommit(_copy));

        _sandbox.Commit(_author, "b.txt", "b\n", "More");
        _sandbox.Must(_author, "push");
        Assert.True(_git.PrepareBranch(_copy, "feature/x", _sandbox.Head(_author)).Ok);
        Assert.Equal("feature/x", _git.CurrentBranch(_copy));
    }

    [Fact]
    public void RefusesADirtyCopyAndAnotherCommit()
    {
        Assert.Contains("not at", _git.PrepareBranch(_copy, "feature/x", new string('1', 40)).Detail);

        File.WriteAllText(Path.Combine(_copy, "scratch.txt"), "mine");
        var refused = _git.PrepareBranch(_copy, "feature/x", _sandbox.Head(_author));
        Assert.False(refused.Ok);
        Assert.Contains("uncommitted", refused.Detail);
        Assert.Equal("mine", File.ReadAllText(Path.Combine(_copy, "scratch.txt")));
    }

    [Fact]
    public void NeverDiscardsLocalCommits()
    {
        _git.PrepareBranch(_copy, "feature/x", _sandbox.Head(_author));
        _sandbox.Commit(_copy, "local.txt", "x\n", "Local");
        var local = _sandbox.Head(_copy);
        _sandbox.Commit(_author, "b.txt", "b\n", "More");
        _sandbox.Must(_author, "push");

        Assert.False(_git.PrepareBranch(_copy, "feature/x", _sandbox.Head(_author)).Ok);

        Assert.Equal(local, _sandbox.Head(_copy));
    }

    [Theory]
    [InlineData("--upload-pack=x")]
    [InlineData("missing")]
    public void RefusesABranchItCannotUse(string branch) =>
        Assert.False(_git.PrepareBranch(_copy, branch, _sandbox.Head(_author)).Ok);
}
