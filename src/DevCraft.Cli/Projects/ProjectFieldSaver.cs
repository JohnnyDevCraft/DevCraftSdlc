using System.Text.Json.Nodes;
using DevCraft.Cli.Menus;
using DevCraft.Core.Api;

namespace DevCraft.Cli.Projects;

/// <summary>
/// Saves Project fields read-change-write (Beta 12 TASK-050): a fresh <c>GET /api/projects/{id}</c>, only the fields
/// whose content differs are changed, and the whole record goes back with <c>PUT</c>, so every other field survives.
/// </summary>
public static class ProjectFieldSaver
{
    /// <summary>
    /// Returns the keys that were written; empty when nothing differed (no call is made) or the save failed. Pass
    /// <paramref name="reportUnchanged"/> false when the caller reports the unchanged case itself.
    /// </summary>
    public static IReadOnlyList<string> Save(CliSession session, Guid projectId, IReadOnlyDictionary<string, string?> values, string? done = null, bool reportUnchanged = true)
    {
        var current = session.Call(ct => session.Client.GetProjectJsonAsync(projectId, ct));
        if (!current.IsSuccess || current.Value is null)
        {
            session.Report(current);
            return [];
        }

        JsonObject project = current.Value;
        List<string> changed = values
            .Where(pair => !string.Equals(Normalize(project[pair.Key]?.GetValue<string>()), Normalize(pair.Value), StringComparison.Ordinal))
            .Select(pair => pair.Key)
            .ToList();
        if (changed.Count == 0)
        {
            if (reportUnchanged)
            {
                session.Console.WriteStatus("Nothing changed; nothing was saved.");
            }

            return [];
        }

        foreach (string key in changed)
        {
            project[key] = values[key];
        }

        var saved = session.Call(ct => session.Client.UpdateProjectJsonAsync(projectId, project, ct));
        session.Report(saved, done ?? $"Saved {string.Join(", ", changed)}.");
        return saved.IsSuccess ? changed : [];
    }

    private static string Normalize(string? value) => (value ?? "").Replace("\r\n", "\n", StringComparison.Ordinal).TrimEnd();
}
