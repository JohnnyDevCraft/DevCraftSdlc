using DevCraft.Cli.Menus;
using DevCraft.Core.Api;
using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Library;

namespace DevCraft.Cli.Library;

/// <summary>
/// Import Existing Library and Import from URL (TASK-068, R6.4 to R6.6). Both are safe to repeat and show every counter
/// the service's answer carries. Also opened from Settings through <see cref="CliScreens"/> (R8.5).
/// </summary>
public sealed class LibraryImportScreen(CliSession session)
{
    public const string FolderTitle = "Import Existing Library";
    public const string UrlPrompt = "GitHub repository URL (https://github.com/owner/repo)";

    /// <summary>Asks for a <c>.devcraft</c> folder, pre-filled with the profile folder. Keeping the default sends no body.</summary>
    public void ImportFolder()
    {
        string profile = V1LibraryImporter.DefaultProfileFolder();
        FieldEditResult form = session.Console.EditFields(new FieldEditOptions(FolderTitle, [new FieldEditField("folder", ".devcraft folder", profile, Required: true)]));
        if (!form.Saved)
        {
            session.Console.WriteStatus("Cancelled; nothing was imported.");
            return;
        }

        string folder = form.Values.GetValueOrDefault("folder", "").Trim();
        string? chosen = folder.Length == 0 || folder == profile ? null : folder;
        Show(session.Call(ct => session.Client.ImportLibraryFolderAsync(chosen, ct)));
    }

    /// <summary>Asks for a repository URL (a single free-text prompt, TASK-106); the service refuses hosts other than GitHub.</summary>
    public void ImportUrl()
    {
        string url = session.Console.Ask(UrlPrompt).Trim();
        if (url.Length == 0)
        {
            session.Console.WriteStatus("No URL given; nothing was imported.");
            return;
        }

        Show(session.Call(ct => session.Client.ImportLibraryRepoAsync(url, ct)));
    }

    private void Show(ApiResult<LibraryImportResponse> result)
    {
        if (!result.IsSuccess || result.Value is null)
        {
            session.Report(result);
            return;
        }

        foreach (string line in Lines(result.Value))
        {
            session.Console.WriteStatus(line);
        }
    }

    /// <summary>The result as text: source, the counters that are present, each item not added or unchanged, and errors.</summary>
    public static List<string> Lines(LibraryImportResponse response)
    {
        List<string> lines = [];
        if (response.Source is { Length: > 0 } source)
        {
            lines.Add($"Source: {source}");
        }

        if (response.ProfileFolder is { Length: > 0 } folder)
        {
            lines.Add($"Folder: {folder}");
        }

        List<string> counters = new (string Label, int? Value)[]
            {
                ("added", response.Added), ("updated", response.Updated), ("unchanged", response.Unchanged), ("skipped", response.Skipped),
                ("locally modified", response.LocallyModified), ("failed", response.Failed),
            }
            .Where(c => c.Value is not null)
            .Select(c => $"{c.Value} {c.Label}")
            .ToList();
        lines.Add(counters.Count == 0 ? "Import finished." : "Import finished: " + string.Join(", ", counters) + ".");

        foreach (LibraryImportItemView item in (response.Items ?? []).Where(i => i.Outcome is "LocallyModified" or "Failed"))
        {
            string outcome = item.Outcome == "LocallyModified" ? "locally modified, kept" : "failed";
            lines.Add($"{item.Kind}: {item.Name} - {outcome}{(item.Reason is { Length: > 0 } reason ? ": " + reason : "")}");
        }

        // The folder import repeats failed items in errors; show each reason once.
        HashSet<string> shown = (response.Items ?? []).Where(i => i.Outcome == "Failed").Select(i => $"{i.Name}: {i.Reason}").ToHashSet(StringComparer.Ordinal);
        lines.AddRange((response.Errors ?? []).Where(e => !shown.Contains(e)).Select(e => "Error: " + e));
        return lines;
    }
}
