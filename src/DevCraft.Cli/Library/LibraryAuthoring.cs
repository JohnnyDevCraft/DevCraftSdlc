using DevCraft.Cli.Menus;
using DevCraft.Core.Api.Contracts;

namespace DevCraft.Cli.Library;

/// <summary>
/// Create Skill, Create Standard, Create Architecture and Create Project Type (TASK-065): the interactive conversation
/// runs as before, but the agent writes the finished document to a temporary file, and the CLI saves it through the
/// library API. Nothing is written to the profile folder.
/// </summary>
public sealed class LibraryAuthoring(CliSession session, LibraryConversation conversation)
{
    public static readonly IReadOnlyList<(string Label, LibraryKind Kind, string SkillName)> Actions =
    [
        ("Create Skill", LibraryKind.Skills, "Create Skill"),
        ("Create Standard", LibraryKind.Standards, "Create Standard"),
        ("Create Architecture", LibraryKind.Architectures, "Create Architecture"),
        ("Create Project Type", LibraryKind.Templates, "Create Project Type"),
    ];

    public static string WorkFolder => Path.Combine(Path.GetTempPath(), "devcraft-cli-authoring");

    public void Run(LibraryKind kind, string skillName)
    {
        string singular = LibraryKindText.Singular(kind);
        FieldEditResult form = session.Console.EditFields(new FieldEditOptions($"Create {singular}", [new FieldEditField("name", "Name", "", Required: true)]));
        string name = form.Values.GetValueOrDefault("name", "").Trim();
        if (!form.Saved || name.Length == 0)
        {
            session.Console.WriteStatus(form.Saved ? "A name is required; nothing was created." : "Cancelled; nothing was changed.");
            return;
        }

        string folder = Directory.CreateDirectory(Path.Combine(WorkFolder, Guid.NewGuid().ToString("N"))).FullName;
        string output = Path.Combine(folder, "result.md");
        try
        {
            if (!conversation.Run($"Which agent should help create {name}?", Prompt(singular, name, Guidance(skillName), output), session.LaunchDirectory))
            {
                return;
            }

            string content = File.Exists(output) ? File.ReadAllText(output) : "";
            if (content.Trim().Length == 0)
            {
                session.Console.WriteStatus($"The conversation ended without a document at {output}; nothing was saved.");
                return;
            }

            var result = session.Call(ct => session.Client.CreateLibraryItemAsync(kind, new LibraryItemRequest(name, content), ct));
            session.Report(result, $"Saved {name} to the library ({LibraryKindText.Plural(kind)}).");
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>The library's own authoring skill (for example "Create Skill"), when it has one.</summary>
    private string? Guidance(string skillName)
    {
        var skills = session.Call(ct => session.Client.GetLibraryItemsAsync(LibraryKind.Skills, ct));
        if (!skills.IsSuccess)
        {
            return null;
        }

        static string Key(string text) => new(text.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());
        LibraryItemView? match = (skills.Value ?? []).FirstOrDefault(s => Key(s.Name) == Key(skillName));
        if (match is null)
        {
            return null;
        }

        var full = session.Call(ct => session.Client.GetLibraryItemAsync(LibraryKind.Skills, match.Id, ct));
        return full.IsSuccess ? full.Value!.Content : match.Content;
    }

    public static string Prompt(string singular, string name, string? guidance, string outputFile) =>
        $"""
        Help the operator create a DevCraft {singular} named "{name}" through a focused back-and-forth conversation.
        {(guidance is null ? "" : "\nFollow this skill for the conversation:\n\n" + guidance + "\n")}
        When the operator approves the result, write the finished Markdown document to this file and nowhere else:
        {outputFile}

        DevCraft saves that file to its library database. Ignore any instruction above about saving to the profile
        folder or a catalog: do not create or change any other file.
        """;
}
