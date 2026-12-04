namespace DevCraft.Cli.Tests.Beta12;

/// <summary>The release version is 2.0.0-beta.12 everywhere it is current (Beta 12 R9.5, TEST-070).</summary>
public sealed class CurrentVersionTests
{
    private static string RepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "DevCraft.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }

    [Fact]
    public void CurrentVersionIsBeta12()
    {
        Assert.Equal("2.0.0-beta.12", DevCraftCurrentVersionProvider.Get());
    }

    [Theory]
    [InlineData("Directory.Build.props")]
    [InlineData("src/DevCraft.UI/package.json")]
    [InlineData("src/DevCraft.UI/package-lock.json")]
    [InlineData("README.md")]
    public void VersionFilesSayBeta12AndNotBeta11(string relative)
    {
        var text = File.ReadAllText(Path.Combine(RepoRoot(), relative));

        Assert.Contains("2.0.0-beta.12", text);
        Assert.DoesNotContain("2.0.0-beta.11", text);
    }
}
