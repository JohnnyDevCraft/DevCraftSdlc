using DevCraft.Core.Git;

namespace DevCraft.Core.Tests.Git;

/// <summary>What is stored as a Project's remote: no HTTP credentials, an SSH user kept (WI-151 R5, TEST-016).</summary>
public sealed class StoredRemoteUrlTests
{
    [Theory]
    [InlineData("https://tok@host/r", "https://host/r")]
    [InlineData("https://user:secret@github.com/a/b.git", "https://github.com/a/b.git")]
    [InlineData("http://user:secret@host/r", "http://host/r")]
    [InlineData("ssh://git:pw@host/r", "ssh://git@host/r")]
    [InlineData("ssh://git@host/r", "ssh://git@host/r")]
    [InlineData("git@host:o/r.git", "git@host:o/r.git")]
    [InlineData("https://github.com/a/b", "https://github.com/a/b")]
    [InlineData("", "")]
    public void StoredUrlKeepsSshUserDropsHttpCredentials(string url, string expected) =>
        Assert.Equal(expected, StoredRemoteUrl.Clean(url));
}
