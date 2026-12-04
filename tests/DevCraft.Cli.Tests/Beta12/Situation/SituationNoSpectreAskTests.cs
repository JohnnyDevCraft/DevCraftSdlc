namespace DevCraft.Cli.Tests.Beta12.Situation;

/// <summary>
/// TEST-073 for Package 7's folders (AN-20): create and edit inputs use Terminal.Gui forms, so <c>Ask(</c> appears only
/// at the allowed single free-text prompts (the Assist question).
/// </summary>
public sealed class SituationNoSpectreAskTests
{
    private static readonly string[] Folders = ["Situation", "Assist"]; // Settings: SettingsAskScanTests

    private static readonly string[] Allowed = ["Ask(\"What should the agent help with?\")"];

    [Fact]
    public void NoSpectreAskForEdits()
    {
        string cli = Path.Combine(RepositoryRoot(), "src", "DevCraft.Cli");

        var offenders = Folders
            .SelectMany(folder => Directory.EnumerateFiles(Path.Combine(cli, folder), "*.cs", SearchOption.AllDirectories))
            .SelectMany(file => File.ReadAllLines(file).Select((line, index) => (file, line, index)))
            .Where(x => x.line.Contains("Ask(", StringComparison.Ordinal) && !Allowed.Any(a => x.line.Contains(a, StringComparison.Ordinal)))
            .Select(x => $"{Path.GetRelativePath(cli, x.file)}:{x.index + 1}: {x.line.Trim()}")
            .ToList();

        Assert.Empty(offenders);
    }

    private static string RepositoryRoot()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "DevCraft.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("DevCraft.slnx not found above the test output.");
    }
}
