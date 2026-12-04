namespace DevCraft.Cli.Tests.Beta12;

/// <summary>
/// TEST-073 for Packages 5 and 6: under <c>Cli/Agents</c> and <c>Cli/Library</c>, <c>Ask(</c> appears only at the
/// allowed single free-text prompts with no default (TASK-106, AN-20). Every create or edit uses EditFields or EditText.
/// </summary>
public sealed class AgentsLibraryNoSpectreAskTests
{
    private static readonly string[] Folders = ["Agents", "Library"];

    /// <summary>The files allowed to call Ask, and why.</summary>
    private static readonly Dictionary<string, string> Allowed = new(StringComparer.Ordinal)
    {
        ["LibraryImportScreen.cs"] = "the GitHub URL for Import from URL",
    };

    [Fact]
    public void NoSpectreAskForEdits()
    {
        var cli = Path.Combine(HandoffUsesConfiguredSystemsTests.RepositoryRoot(), "src", "DevCraft.Cli");
        var offenders = Folders
            .Select(folder => Path.Combine(cli, folder))
            .Where(Directory.Exists)
            .SelectMany(folder => Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories))
            .Where(file => File.ReadAllText(file).Contains(".Ask(", StringComparison.Ordinal))
            .Select(Path.GetFileName)
            .Where(name => !Allowed.ContainsKey(name!))
            .ToList();

        Assert.Empty(offenders);
    }
}
