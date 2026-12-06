namespace DevCraft.Cli.Tests.Beta13;

/// <summary>The Manager setup guide exists with every section R35 asks for (WI-128 TASK-150, TEST-150).</summary>
public sealed class ManagerSetupDocTests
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

    [Theory]
    [InlineData("Prerequisites")]
    [InlineData("OAuth client")]
    [InlineData("First sync")]
    [InlineData("What is sent")]
    [InlineData("MCP")]
    [InlineData("Validation")]
    [InlineData("Troubleshooting")]
    [InlineData("Disconnect")]
    [InlineData("Backup")]
    [InlineData("Rollback")]
    public void SetupGuideHasSection(string heading)
    {
        string[] lines = File.ReadAllLines(Path.Combine(RepoRoot(), "MANAGER-SETUP.md"));

        Assert.Contains(lines, line => line.StartsWith("## ", StringComparison.Ordinal)
            && line[3..].StartsWith(heading, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void ReadmeLinksTheSetupGuide()
    {
        Assert.Contains("(MANAGER-SETUP.md)", File.ReadAllText(Path.Combine(RepoRoot(), "README.md")));
    }

    [Fact]
    public void ReleaseNotesForBeta13Exist()
    {
        string notes = File.ReadAllText(Path.Combine(RepoRoot(), "docs", "release-notes", "v2.0.0-beta.13.md"));

        Assert.Contains("WI-129", notes);
        Assert.Contains("schema version 11", notes, StringComparison.OrdinalIgnoreCase);
    }
}
