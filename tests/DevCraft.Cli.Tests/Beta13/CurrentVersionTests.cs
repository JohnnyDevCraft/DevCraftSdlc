using System.Diagnostics;

namespace DevCraft.Cli.Tests.Beta13;

/// <summary>The release version is 2.0.0-beta.13 everywhere it is current (WI-128 R36, TEST-151).</summary>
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
    public void CurrentVersionIsBeta13()
    {
        Assert.Equal("2.0.0-beta.13", DevCraftCurrentVersionProvider.Get());
    }

    [Theory]
    [InlineData("Directory.Build.props")]
    [InlineData("src/DevCraft.UI/package.json")]
    [InlineData("src/DevCraft.UI/package-lock.json")]
    [InlineData("README.md")]
    [InlineData("docs/parity-inventory.md")]
    public void VersionFilesSayBeta13AndNotBeta12(string relative)
    {
        var text = File.ReadAllText(Path.Combine(RepoRoot(), relative));

        Assert.Contains("2.0.0-beta.13", text);
        Assert.DoesNotContain("2.0.0-beta.12", text);
    }

    /// <summary>
    /// The tracked files that may still name the previous version: feature history in <c>.devcraft/AGENT.md</c> and the
    /// tests that check it, the schema history comment, the Beta 12 test folder, this test, the Manager rollback steps and
    /// release notes.
    /// </summary>
    private static readonly string[] HistoricalBeta12Files =
    [
        ".devcraft/AGENT.md",
        "src/DevCraft.Core/Data/SchemaUpgrader.cs",
        "tests/DevCraft.Cli.Tests/ShippedProfileDocsTests.cs",
        "tests/DevCraft.Cli.Tests/Beta13/CurrentVersionTests.cs",
        // The rollback steps name the previous version on purpose.
        "MANAGER-SETUP.md",
    ];

    [Fact]
    public async Task GitGrepFindsBeta12OnlyInHistoryAndReleaseNotes()
    {
        ProcessStartInfo info = new("git") { WorkingDirectory = RepoRoot(), RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (string argument in new[] { "grep", "-l", "--fixed-strings", "2.0.0-beta.12" })
        {
            info.ArgumentList.Add(argument);
        }

        using Process git = Process.Start(info)!;
        var output = git.StandardOutput.ReadToEndAsync();
        var error = git.StandardError.ReadToEndAsync();
        await git.WaitForExitAsync();
        string found = await output;
        string failure = await error;

        // git grep exits 1 when nothing matches, which is fine; anything above 1 is a git failure.
        Assert.True(git.ExitCode <= 1, $"git grep failed ({git.ExitCode}): {failure}");
        string[] files = found.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        Assert.All(files, file => Assert.True(
            HistoricalBeta12Files.Contains(file)
                || file.StartsWith("tests/DevCraft.Cli.Tests/Beta12/", StringComparison.Ordinal)
                || file.Contains("release-notes", StringComparison.OrdinalIgnoreCase),
            $"{file} names 2.0.0-beta.12 but is not history or release notes"));
    }
}
