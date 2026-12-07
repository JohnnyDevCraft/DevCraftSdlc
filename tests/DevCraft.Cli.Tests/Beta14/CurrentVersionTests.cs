using System.Diagnostics;
using DevCraft.Cli.Tests.Beta13;

namespace DevCraft.Cli.Tests.Beta14;

/// <summary>
/// The release version is 2.0.0-beta.14 everywhere it is current (WI-128: the Manager integration ships after master's
/// 2.0.0-beta.13). It replaces the Beta 13 version test, so only one current-version test is active.
/// </summary>
public sealed class CurrentVersionTests
{
    [Fact]
    public void CurrentVersionIsBeta14()
    {
        Assert.Equal("2.0.0-beta.14", DevCraftCurrentVersionProvider.Get());
    }

    [Theory]
    [InlineData("Directory.Build.props")]
    [InlineData("src/DevCraft.UI/package.json")]
    [InlineData("src/DevCraft.UI/package-lock.json")]
    [InlineData("README.md")]
    public void VersionFilesSayBeta14AndNotBeta13(string relative)
    {
        var text = RepoFiles.Read(relative);

        Assert.Contains("2.0.0-beta.14", text);
        Assert.DoesNotContain("2.0.0-beta.13", text);
    }

    [Fact]
    public void ReadmeHasBothInstallerExamplesOnBeta14()
    {
        var readme = RepoFiles.Read("README.md");

        Assert.Contains("DEVCRAFT_VERSION=\"2.0.0-beta.14\"", readme);
        Assert.Contains("$env:DEVCRAFT_VERSION=\"2.0.0-beta.14\"", readme);
    }

    /// <summary>
    /// Tracked files that may still name the previous version: comments that date a beta.13 behaviour (terminal sessions,
    /// schema version 10), the terminals guide, the Manager rollback step (reinstall beta.13), this test, and release notes.
    /// </summary>
    private static readonly string[] HistoricalBeta13Files =
    [
        "MANAGER-SETUP.md",
        "docs/terminals.md",
        "src/DevCraft.Core/Automation/AutomationEngine.Lifecycle.cs",
        "src/DevCraft.Core/Automation/ISessionControl.cs",
        "src/DevCraft.Core/Automation/RunSessions.cs",
        "src/DevCraft.Core/Data/SchemaUpgrader.cs",
        "src/DevCraft.Core/Data/SchemaV10.cs",
        "src/DevCraft.Core/Domain/Entities.cs",
        "tests/DevCraft.Core.Tests/SchemaUpgradeV10Tests.cs",
        "tests/DevCraft.Cli.Tests/Beta13/DocsTests.cs",
        "tests/DevCraft.Cli.Tests/Beta14/CurrentVersionTests.cs",
    ];

    [Fact]
    public async Task GitGrepFindsBeta13OnlyInHistoryAndReleaseNotes()
    {
        ProcessStartInfo info = new("git") { WorkingDirectory = RepoFiles.Root(), RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (string argument in new[] { "grep", "-l", "--fixed-strings", "2.0.0-beta.13" })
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
            HistoricalBeta13Files.Contains(file) || file.Contains("release-notes", StringComparison.OrdinalIgnoreCase),
            $"{file} names 2.0.0-beta.13 but is not history or release notes"));
    }
}
