using DevCraft.Core.Automation;

namespace DevCraft.Core.Tests;

/// <summary>
/// Cloning a missing copy from a stored remote (WI-151 security review L1 and L4): a remote that looks like an option is
/// never read as one, and a failure never echoes credentials.
/// </summary>
public class GitInspectorCloneTests
{
    private readonly GitInspector _git = new();

    [Fact]
    public void Clone_RemoteThatLooksLikeAnOption_IsNotReadAsOne()
    {
        using var sandbox = new GitSandbox();
        var marker = Path.Combine(sandbox.Root, "ran");
        var target = Path.Combine(sandbox.Root, "copy");

        Assert.Throws<InvalidOperationException>(() => _git.Clone($"--upload-pack=touch {marker}", target));

        Assert.False(File.Exists(marker));
    }

    [Fact]
    public void CloneArguments_EndOptionsBeforeTheRemote()
    {
        var arguments = GitInspector.CloneArguments("--upload-pack=x", "/tmp/copy");

        Assert.Equal(["clone", "--end-of-options", "--upload-pack=x", "/tmp/copy"], arguments);
    }

    [Fact]
    public void Clone_Failure_MasksCredentialsInTheMessage()
    {
        using var sandbox = new GitSandbox();
        var target = Path.Combine(sandbox.Root, "copy");

        var error = Assert.Throws<InvalidOperationException>(() => _git.Clone("https://user:hunter2@127.0.0.1:1/none.git", target));

        Assert.DoesNotContain("hunter2", error.Message, StringComparison.Ordinal);
        Assert.Contains("127.0.0.1", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Clone_FromLocalRemote_StillWorks()
    {
        using var sandbox = new GitSandbox();
        var remote = sandbox.CreateRemote();
        var target = Path.Combine(sandbox.Root, "copy");

        _git.Clone(remote, target);

        Assert.True(_git.Exists(target));
    }
}
