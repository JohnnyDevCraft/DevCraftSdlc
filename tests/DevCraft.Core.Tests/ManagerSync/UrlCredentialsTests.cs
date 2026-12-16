using DevCraft.Core.Secrets;

namespace DevCraft.Core.Tests.ManagerSync;

/// <summary>TEST-043 (shared helper, reused by TASK-081): <c>user:pass@</c> never leaves the machine (R18).</summary>
public class UrlCredentialsTests
{
    [Theory]
    [InlineData("https://user:p%40ss@github.com/Org/Repo.git", "https://github.com/Org/Repo.git")]
    [InlineData("https://ghp_token123@github.com/Org/Repo", "https://github.com/Org/Repo")]
    [InlineData("http://user:pass@host:8080/path?q=1#x", "http://host:8080/path?q=1#x")]
    [InlineData("ssh://git:secret@example.com/repo", "ssh://example.com/repo")]
    [InlineData("git+https://TOKEN@host/r", "git+https://host/r")]
    [InlineData("ssh://user:pa/ss@host/r", "ssh://host/r")]
    [InlineData("user:token@host:o/r.git", "user@host:o/r.git")]
    public void StripFromUrl_RemovesUserInfo(string url, string expected)
    {
        Assert.Equal(expected, UrlCredentials.StripFromUrl(url));
    }

    [Theory]
    [InlineData("https://github.com/Org/Repo")]
    [InlineData("git@github.com:Org/Repo.git")]
    [InlineData("https://github.com/Org/Repo/pull/7?author=a@b.c")]
    [InlineData("https://host:443/o/r@v1")]
    [InlineData("")]
    public void StripFromUrl_LeavesUrlsWithoutCredentials(string url)
    {
        Assert.Equal(url, UrlCredentials.StripFromUrl(url));
    }

    [Fact]
    public void StripFromUrl_Null_IsNull()
    {
        Assert.Null(UrlCredentials.StripFromUrl(null));
    }

    [Fact]
    public void MaskInText_MasksEveryUrlInText()
    {
        var text = "fatal: unable to access 'https://user:hunter2@github.com/Org/Repo.git/' and http://tok@host/x";

        var masked = UrlCredentials.MaskInText(text);

        Assert.Equal("fatal: unable to access 'https://***@github.com/Org/Repo.git/' and http://***@host/x", masked);
    }
}
