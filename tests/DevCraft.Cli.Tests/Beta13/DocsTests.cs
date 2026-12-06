using DevCraft.Core.Automation;

namespace DevCraft.Cli.Tests.Beta13;

/// <summary>
/// The terminals guide lists every catalog terminal under its platform with its window-close capability, the README
/// links it, and the beta.13 release notes have a smoke-results section (Spec R12.1, R12.2, TEST-071). The test reads
/// the catalog, so a new terminal fails it until it is documented.
/// </summary>
public sealed class DocsTests
{
    private static string Section(string doc, string heading)
    {
        var start = doc.IndexOf("\n### " + heading + "\n", StringComparison.Ordinal);
        Assert.True(start >= 0, $"docs/terminals.md has no '### {heading}' section");
        var end = doc.IndexOf("\n#", start + 5, StringComparison.Ordinal);
        return end < 0 ? doc[start..] : doc[start..end];
    }

    [Theory]
    [InlineData(TerminalPlatform.Linux, "Linux")]
    [InlineData(TerminalPlatform.MacOS, "macOS")]
    [InlineData(TerminalPlatform.Windows, "Windows")]
    public void TerminalsDoc_ListsEveryCatalogTerminal(TerminalPlatform platform, string heading)
    {
        var section = Section(RepoFiles.Read("docs/terminals.md").Replace("\r\n", "\n"), heading);

        foreach (var entry in TerminalCatalog.For(platform))
        {
            var row = section.Split('\n').FirstOrDefault(l => l.StartsWith("| " + entry.Name + " | `", StringComparison.Ordinal));
            Assert.True(row is not null, $"{heading}: no row for {entry.Name}");
            Assert.Contains($"`{entry.Id}`", row);
            Assert.Contains($"`{entry.Close}`", row);
        }
    }

    [Fact]
    public void Readme_LinksTheTerminalsGuide()
    {
        Assert.Contains("(docs/terminals.md)", RepoFiles.Read("README.md"));
    }

    [Fact]
    public void ReleaseNotes_HaveASmokeResultsTable_ForEveryPlatform()
    {
        var notes = RepoFiles.Read("docs/release-notes/2.0.0-beta.13.md");

        Assert.Contains("## Smoke results", notes);
        foreach (var platform in new[] { "| Linux", "| macOS", "| Windows" })
        {
            Assert.Contains(platform, notes);
        }
    }
}
