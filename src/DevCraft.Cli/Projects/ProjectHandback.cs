using System.Text.Json.Nodes;

namespace DevCraft.Cli.Projects;

/// <summary>
/// The temp hand-back folder of an interactive project session (Beta 12 TASK-053, AN-10): the current Project fields
/// as files the agent edits, compared afterwards with what was written. Disposing deletes the folder. Nothing is
/// written to the repository's <c>.devcraft</c> folder.
/// </summary>
public sealed class ProjectHandback : IDisposable
{
    private readonly Dictionary<ProjectField, string> _written = [];

    public ProjectHandback(JsonObject project)
    {
        // Private per run (mode 0700 on Unix): other users can't read the fields or swap the files.
        Folder = Directory.CreateTempSubdirectory("devcraft-handback-").FullName;
        foreach (ProjectField field in ProjectFields.Handback)
        {
            string text = project[field.Key]?.GetValue<string>() ?? "";
            File.WriteAllText(Path.Combine(Folder, field.HandbackFile), text);
            _written[field] = text;
        }
    }

    public string Folder { get; }

    /// <summary>
    /// The fields whose file the agent changed, with the new text, in hand-back order. A deleted file is unchanged, so
    /// deleting never clears a field behind a confirmation that only lists labels.
    /// </summary>
    public IReadOnlyList<(ProjectField Field, string Text)> Changed()
    {
        List<(ProjectField, string)> changed = [];
        foreach (ProjectField field in ProjectFields.Handback)
        {
            string path = Path.Combine(Folder, field.HandbackFile);
            if (!File.Exists(path))
            {
                continue;
            }

            string text = File.ReadAllText(path);
            if (Normalize(text) != Normalize(_written[field]))
            {
                changed.Add((field, text));
            }
        }

        return changed;
    }

    public void Dispose()
    {
        if (Directory.Exists(Folder))
        {
            Directory.Delete(Folder, recursive: true);
        }
    }

    private static string Normalize(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal).TrimEnd();
}
