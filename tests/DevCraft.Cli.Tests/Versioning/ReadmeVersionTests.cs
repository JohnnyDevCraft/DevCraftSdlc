using System.Text.RegularExpressions;
using DevCraft.Cli.Tests.Beta13;

namespace DevCraft.Cli.Tests.Versioning;

/// <summary>
/// The README never presents a specific release as current, describes how a merge to master publishes the props
/// version, and its bump steps name only Directory.Build.props (WI-136, WI-138); doc headings carry no version.
/// Keyword checks, not prose snapshots.
/// </summary>
public sealed class ReadmeVersionTests
{
    private static string RepoText(string relative) =>
        RepoFiles.Read(relative).Replace("\r\n", "\n", StringComparison.Ordinal);

    private static string[] ReadmeLines() => RepoText("README.md").Split('\n');

    private static string ReleaseSection()
    {
        string readme = RepoText("README.md");
        int start = readme.IndexOf("\n## Release\n", StringComparison.Ordinal);
        Assert.True(start >= 0, "README.md has no '## Release' section.");
        int end = readme.IndexOf("\n## ", start + 1, StringComparison.Ordinal);
        return end < 0 ? readme[start..] : readme[start..end];
    }

    [Fact]
    public void ReadmeInstallerExamplesUsePlaceholder()
    {
        string[] lines = ReadmeLines();

        Assert.Single(lines, line => line.StartsWith("DEVCRAFT_VERSION=\"<version>\" ", StringComparison.Ordinal));
        Assert.Single(lines, line => line.StartsWith("$env:DEVCRAFT_VERSION=\"<version>\";", StringComparison.Ordinal));
    }

    [Fact]
    public void ReadmeHasNoLiteralInstallerVersion()
    {
        Regex literal = new("DEVCRAFT_VERSION=[\"']?\\d");

        Assert.DoesNotContain(ReadmeLines(), line => literal.IsMatch(line));
    }

    [Fact]
    public void ReadmeReleaseSectionDescribesMasterPublishFlow()
    {
        string release = ReleaseSection();

        Assert.Contains("merge to `master`", release);
        Assert.Contains("must match the `<Version>` in `Directory.Build.props`", release);
        Assert.Contains("Do not create the tag or the GitHub Release by hand", release);
    }

    [Fact]
    public void ReadmeBumpStepNamesOnlyProps()
    {
        string release = ReleaseSection();
        int bump = release.IndexOf("### Bumping the version", StringComparison.Ordinal);

        Assert.True(bump >= 0, "README.md '## Release' has no '### Bumping the version' steps.");
        string steps = release[bump..];
        Assert.Contains("`Directory.Build.props`", steps);
        Assert.Contains("docs/release-notes/", steps);
        Assert.Contains("merge", steps);
        Assert.DoesNotContain("npm run version:sync", steps);
        Assert.DoesNotContain("package.json", steps);
        Assert.DoesNotContain("package-lock.json", steps);
    }

    [Theory]
    [InlineData("MANAGER-SETUP.md")]
    [InlineData("docs/parity-inventory.md")]
    public void DocHeadingsCarryNoVersion(string relative)
    {
        string heading = RepoText(relative).Split('\n')[0];

        Assert.DoesNotMatch(new Regex(@"\d+\.\d+\.\d+"), heading);
    }
}
