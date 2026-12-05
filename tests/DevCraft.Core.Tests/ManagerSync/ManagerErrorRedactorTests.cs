using DevCraft.Core.ManagerSync;

namespace DevCraft.Core.Tests.ManagerSync;

/// <summary>TEST-043: local paths and credentials are removed from errors shown in status or synced (R18).</summary>
public class ManagerErrorRedactorTests
{
    private static readonly ManagerErrorRedactor Redactor = new(homeFolder: "/Users/x", dataFolder: "/srv/devcraft/data");

    [Fact]
    public void ReplacesHomeFolderPath()
    {
        var result = Redactor.Redact("Could not open /Users/x/Source/repos/App/.git/config");

        Assert.Equal("Could not open <home>/Source/repos/App/.git/config", result);
    }

    [Fact]
    public void ReplacesDataFolderPath()
    {
        var result = Redactor.Redact("Copy failed in /srv/devcraft/data/copies/WI-12: disk full");

        Assert.Equal("Copy failed in <data-folder>/copies/WI-12: disk full", result);
    }

    [Fact]
    public void ReplacesDataFolderInsideHomeBeforeHome()
    {
        var redactor = new ManagerErrorRedactor(homeFolder: "/Users/x", dataFolder: "/Users/x/.DevCraft/data/");

        Assert.Equal("at <data-folder>/logs", redactor.Redact("at /Users/x/.DevCraft/data/logs"));
    }

    [Theory]
    [InlineData("/Users/someone/work/repo", "<home>/work/repo")]
    [InlineData("/home/someone/work/repo", "<home>/work/repo")]
    [InlineData(@"C:\Users\someone\work\repo", @"<home>\work\repo")]
    public void ReplacesOtherUsersHomeFolders(string input, string expected)
    {
        Assert.Equal(expected, Redactor.Redact(input));
    }

    [Fact]
    public void StripsUrlCredentials()
    {
        var result = Redactor.Redact("fatal: could not read from https://user:pass@github.com/Org/Repo.git");

        Assert.DoesNotContain("user:pass", result);
        Assert.Contains("https://***@github.com/Org/Repo.git", result);
    }

    [Fact]
    public void AppliesServiceLogRedaction()
    {
        var result = Redactor.Redact("token call failed: refresh_token=abcdef0123456789 Authorization: Bearer eyJhbGciOi.abc.def");

        Assert.DoesNotContain("abcdef0123456789", result);
        Assert.DoesNotContain("eyJhbGciOi", result);
    }

    [Fact]
    public void NullStaysNull()
    {
        Assert.Null(Redactor.Redact(null));
    }
}
