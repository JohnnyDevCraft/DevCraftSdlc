using DevCraft.Core.Secrets;

namespace DevCraft.Core.Tests.ManagerSync;

/// <summary>Security review finding 3: token query parameters never leave the machine in synced URLs or text (R18).</summary>
public class UrlTokenParametersTests
{
    [Theory]
    [InlineData("https://gitlab.example.com/o/r/-/merge_requests/3?private_token=glpat-abc", "https://gitlab.example.com/o/r/-/merge_requests/3")]
    [InlineData("https://h.example/x?a=1&access_token=t0k&b=2", "https://h.example/x?a=1&b=2")]
    [InlineData("https://h.example/x?TOKEN=t0k#frag", "https://h.example/x#frag")]
    [InlineData("https://blob.example/f?sv=1&sig=abc%2Fdef&se=2", "https://blob.example/f?sv=1&se=2")]
    public void Strip_RemovesTokenParameters(string url, string expected)
    {
        Assert.Equal(expected, UrlTokenParameters.Strip(url));
    }

    [Theory]
    [InlineData("https://github.com/o/r/pull/7")]
    [InlineData("https://h.example/x?tokens=1&mytoken=2&signature=3")]
    [InlineData("git@github.com:Org/Repo.git")]
    [InlineData("")]
    public void Strip_LeavesOtherUrlsUnchanged(string url)
    {
        Assert.Equal(url, UrlTokenParameters.Strip(url));
    }

    [Fact]
    public void Strip_Null_IsNull()
    {
        Assert.Null(UrlTokenParameters.Strip(null));
    }

    [Fact]
    public void MaskInText_MasksTokenParametersInFreeText()
    {
        var text = "GET https://gitlab.example.com/api/v4/projects?private_token=glpat-abc&page=2 failed; see https://b.example/f?sig=xyz";

        var masked = UrlTokenParameters.MaskInText(text);

        Assert.Equal("GET https://gitlab.example.com/api/v4/projects?private_token=***&page=2 failed; see https://b.example/f?sig=***", masked);
    }
}
