using System.Diagnostics;

namespace DevCraft.Cli.Tests.Beta13;

/// <summary>
/// The release version is 2.0.0-beta.13 everywhere it is current (Spec R12.2, TEST-070). It replaces the Beta 12
/// version test, so only one current-version test is active.
/// </summary>
public sealed class CurrentVersionTests
{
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
    public void VersionFilesSayBeta13AndNotBeta12(string relative)
    {
        var text = RepoFiles.Read(relative);

        Assert.Contains("2.0.0-beta.13", text);
        Assert.DoesNotContain("2.0.0-beta.12", text);
    }

    [Fact]
    public void ReadmeHasBothInstallerExamplesOnBeta13()
    {
        var readme = RepoFiles.Read("README.md");

        Assert.Contains("DEVCRAFT_VERSION=\"2.0.0-beta.13\"", readme);
        Assert.Contains("$env:DEVCRAFT_VERSION=\"2.0.0-beta.13\"", readme);
    }

    /// <summary>
    /// Tracked files that may still name the previous version: feature history in <c>.devcraft/AGENT.md</c> (and the
    /// test that pins it), the schema history comment, the parity inventory written for beta.12, this test, and release notes.
    /// </summary>
    private static readonly string[] HistoricalBeta12Files =
    [
        ".devcraft/AGENT.md",
        "tests/DevCraft.Cli.Tests/ShippedProfileDocsTests.cs",
        "src/DevCraft.Core/Data/SchemaUpgrader.cs",
        "tests/DevCraft.Cli.Tests/Beta13/CurrentVersionTests.cs",
    ];

    [Fact]
    public async Task GitGrepFindsBeta12OnlyInHistoryAndReleaseNotes()
    {
        ProcessStartInfo info = new("git") { WorkingDirectory = RepoFiles.Root(), RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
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
            HistoricalBeta12Files.Contains(file) || file.Contains("release-notes", StringComparison.OrdinalIgnoreCase),
            $"{file} names 2.0.0-beta.12 but is not history or release notes"));
    }
}
