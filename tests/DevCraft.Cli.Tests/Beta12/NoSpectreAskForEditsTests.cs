using System.Text.RegularExpressions;

namespace DevCraft.Cli.Tests.Beta12;

/// <summary>
/// TEST-073 (TASK-106, AN-20) for every new menu folder under <c>src/DevCraft.Cli</c>: create and edit inputs use
/// Terminal.Gui <c>EditFields</c> or <c>EditText</c> forms, so Spectre <c>Ask</c> appears only at the single free-text
/// prompts listed here (the Assist question, a file path or a URL). Replaces the five per-package scans.
/// </summary>
public sealed partial class NoSpectreAskForEditsTests
{
    /// <summary>Each allowed call as <c>folder/file: argument text</c>, with why it may use Ask.</summary>
    private static readonly Dictionary<string, string> Allowed = new(StringComparer.Ordinal)
    {
        ["Assist/AssistAction.cs: \"What should the agent help with?\""] = "the Assist question",
        ["Board/FeatureCommentComposer.cs: ImagePathPrompt"] = "a file path: the image to upload into the comment",
        ["Board/FeatureExporter.cs: $\"Export to which file? (Enter for ./{DefaultFileName(card)})\""] = "a file path: the export target",
        ["Library/LibraryImportScreen.cs: UrlPrompt"] = "a URL: the GitHub library repository",
        ["Projects/CreateProjectFlow.cs: \"Folder to create the project in\""] = "a file path: the new project's folder",
        ["Settings/AgentInstructionsScreen.cs: $\"File to write the {what} to (blank to cancel)\""] = "a file path: where to write the desktop instructions",
        ["WorkItems/WorkItemImportFromUrl.cs: UrlPrompt"] = "a URL: the tracker item to import",
    };

    /// <summary>The folders the per-package scans covered; the suite-wide scan must keep covering them.</summary>
    private static readonly string[] FoldersCoveredBefore =
        ["Agents", "Assist", "Library", "Projects", "RepoGroups", "Settings", "Situation", "WorkItems"];

    [Fact]
    public void NoSpectreAskForEdits()
    {
        var newMenuSources = SourceTree.CSharp("DevCraft.Cli").Where(file => file.Key.Contains('/')).ToList();
        string[] scanned = [.. newMenuSources.Select(file => file.Key.Split('/')[0]).Distinct()];

        List<string> found = [];
        foreach (var (path, text) in newMenuSources)
        {
            found.AddRange(AskCall().Matches(text).Select(m => $"{path}: {Argument(text, m.Index + m.Length)}"));
            found.AddRange(TextPromptUse().Matches(text).Select(_ => $"{path}: TextPrompt"));
        }

        Assert.Empty(FoldersCoveredBefore.Except(scanned));
        Assert.Equal(Allowed.Keys.Order(StringComparer.Ordinal), found.Order(StringComparer.Ordinal));
    }

    /// <summary>The text between the call's opening parenthesis and its matching close.</summary>
    private static string Argument(string text, int start)
    {
        int depth = 1;
        for (int i = start; i < text.Length; i++)
        {
            if (text[i] == '(')
            {
                depth++;
            }
            else if (text[i] == ')' && --depth == 0)
            {
                return text[start..i].Trim();
            }
        }

        throw new FormatException($"Unbalanced Ask( call at offset {start}.");
    }

    [GeneratedRegex(@"\bAsk\s*(?:<[^>()]*>)?\(")]
    private static partial Regex AskCall();

    [GeneratedRegex(@"\bTextPrompt\s*<")]
    private static partial Regex TextPromptUse();
}
