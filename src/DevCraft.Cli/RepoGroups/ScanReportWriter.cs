using System.Text.Json.Nodes;

namespace DevCraft.Cli.RepoGroups;

/// <summary>
/// The Repo Group scan report as lines, in the UI's words, plus every list the UI receives but does not show
/// (<c>linkedRepos</c>, and <c>dirtyCopies</c> or any other list a newer service adds) (R4.4, TASK-041).
/// </summary>
public static class ScanReportWriter
{
    private static readonly (string Key, string Label)[] Lists =
    [
        ("addedRepos", "Added"),
        ("linkedRepos", "Linked to existing projects"),
        ("createdProjects", "New projects"),
        ("localOnlyRepos", "Local only (no origin)"),
    ];

    private static readonly HashSet<string> Known = ["addedRepos", "linkedRepos", "createdProjects", "localOnlyRepos", "missing", "skipped", "notes", "remoteUpdates", "remoteConflicts"];

    /// <summary>Remote refresh outcomes (WI-151 R7); the service masks every URL in their notes.</summary>
    private static readonly (string Key, string Label)[] RemoteLists = [("remoteUpdates", "Remote updated"), ("remoteConflicts", "Remote conflict")];

    public static IReadOnlyList<string> Lines(JsonObject report)
    {
        List<string> lines =
        [
            $"Scan of {Text(report, "path")}: {Number(report, "added")} added ({Number(report, "linked")} linked, {Number(report, "projectsCreated")} new projects, " +
            $"{Number(report, "localOnly")} local only), {Number(report, "existing")} existing, {Items(report, "missing").Count} missing, {Items(report, "skipped").Count} skipped.",
        ];
        foreach (var (key, label) in Lists)
        {
            if (Items(report, key) is { Count: > 0 } items)
            {
                lines.Add($"{label}: {string.Join(", ", items)}");
            }
        }

        if (Items(report, "missing") is { Count: > 0 } missing)
        {
            lines.Add($"Missing: {string.Join(", ", missing)}. The records are kept; remove them from Repositories if they are gone for good.");
        }

        if (Items(report, "skipped") is { Count: > 0 } skipped)
        {
            lines.Add($"Not git folders: {string.Join(", ", skipped)}");
        }

        foreach (var (key, label) in RemoteLists)
        {
            if (report[key] is JsonArray entries)
            {
                lines.AddRange(entries.OfType<JsonObject>().Select(entry => $"{label}: {entry["note"]?.ToString() ?? entry["project"]?.ToString() ?? ""}"));
            }
        }

        lines.AddRange(Items(report, "notes"));
        foreach (var (key, value) in report)
        {
            if (!Known.Contains(key) && value is JsonArray array && array.Count > 0)
            {
                lines.Add($"{Label(key)}: {string.Join(", ", array.Select(v => v?.ToString() ?? ""))}");
            }
        }

        return lines;
    }

    public static void Write(IConsoleInteraction console, JsonObject? report)
    {
        if (report is null)
        {
            return;
        }

        foreach (string line in Lines(report))
        {
            console.WriteStatus(line);
        }
    }

    private static string Text(JsonObject report, string key) => report[key]?.ToString() ?? "";

    private static int Number(JsonObject report, string key) =>
        report[key] is JsonValue value && value.TryGetValue(out int number) ? number : 0;

    private static List<string> Items(JsonObject report, string key) =>
        report[key] is JsonArray array ? array.Select(v => v?.ToString() ?? "").ToList() : [];

    /// <summary><c>dirtyCopies</c> becomes "Dirty copies".</summary>
    private static string Label(string key)
    {
        System.Text.StringBuilder text = new();
        foreach (char c in key)
        {
            if (char.IsUpper(c))
            {
                text.Append(' ').Append(char.ToLowerInvariant(c));
            }
            else
            {
                text.Append(text.Length == 0 ? char.ToUpperInvariant(c) : c);
            }
        }

        return text.ToString();
    }
}
