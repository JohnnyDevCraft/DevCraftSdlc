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
    [InlineData("git+https://TOKEN@host/r", "git+https://host/r")]
    [InlineData("git+http://user:secret@host/r", "git+http://host/r")]
    [InlineData("ssh://user:pa/ss@host/r", "ssh://user@host/r")]
    [InlineData("user:token@host:o/r.git", "user@host:o/r.git")]
    [InlineData("ssh://git@host:22/o/r@v1", "ssh://git@host:22/o/r@v1")]
    [InlineData("https://host:443/o/r@v1", "https://host:443/o/r@v1")]
    public void StoredUrlKeepsSshUserDropsHttpCredentials(string url, string expected) =>
        Assert.Equal(expected, StoredRemoteUrl.Clean(url));

    /// <summary>Security review L3: what reports and logs show never carries a credential, in any of the rarer forms.</summary>
    [Theory]
    [InlineData("git+https://TOKEN@host/r", "TOKEN")]
    [InlineData("ssh://user:pa/ss@host/r", "pa/ss")]
    [InlineData("user:token@host:o/r.git", "token")]
    [InlineData("https://user:hunter2@host/a/b.git", "hunter2")]
    public void DisplayMasksEveryCredentialForm(string url, string secret)
    {
        var shown = StoredRemoteUrl.Display(url);

        Assert.DoesNotContain(secret, shown, StringComparison.Ordinal);
        Assert.Contains("host", shown, StringComparison.Ordinal);
    }

    /// <summary>
    /// Security review L1: only a URL or the scp form may become a stored remote. A plain disk path is refused, so a copy cloned
    /// from disk is stored only in the <c>file:///</c> form (review N8, documented in MANAGER-SETUP.md).
    /// </summary>
    [Theory]
    [InlineData("https://github.com/a/b.git", true)]
    [InlineData("ssh://git@host/r", true)]
    [InlineData("git@github.com:a/b.git", true)]
    [InlineData("host.example:a/b", true)]
    [InlineData("file:///srv/git/app.git", true)]
    [InlineData("file:///C:/repos/app.git", true)]
    [InlineData("file:///srv/my repos/app.git", false)]
    [InlineData("--upload-pack=touch /tmp/x", false)]
    [InlineData("-uhost:a/b", false)]
    [InlineData("ext::sh -c touch% /tmp/x", false)]
    [InlineData("/Users/me/repos/app.git", false)]
    [InlineData("../app.git", false)]
    [InlineData("", false)]
    public void OnlyUrlsAndScpFormAreRepositoryAddresses(string url, bool expected) =>
        Assert.Equal(expected, StoredRemoteUrl.IsRepositoryAddress(url));
}
