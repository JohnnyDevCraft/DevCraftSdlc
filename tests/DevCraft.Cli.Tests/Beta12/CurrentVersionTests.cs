using System.Diagnostics;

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

    /// <summary>
    /// The tracked files that may still name the previous version: feature history in <c>.devcraft/AGENT.md</c>, this
    /// test, and release notes.
    /// </summary>
    private static readonly string[] HistoricalBeta11Files = [".devcraft/AGENT.md", "tests/DevCraft.Cli.Tests/Beta12/CurrentVersionTests.cs"];

    [Fact]
    public async Task GitGrepFindsBeta11OnlyInHistoryAndReleaseNotes()
    {
        ProcessStartInfo info = new("git") { WorkingDirectory = RepoRoot(), RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (string argument in new[] { "grep", "-l", "--fixed-strings", "2.0.0-beta.11" })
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
            HistoricalBeta11Files.Contains(file) || file.Contains("release-notes", StringComparison.OrdinalIgnoreCase),
            $"{file} names 2.0.0-beta.11 but is not history or release notes"));
    }
}
