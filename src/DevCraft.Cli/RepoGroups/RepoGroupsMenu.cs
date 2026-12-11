using System.Globalization;
using System.Text.Json.Nodes;
using DevCraft.Cli.Menus;
using DevCraft.Cli.Navigation;
using DevCraft.Core.Api;
using DevCraft.Core.Domain;

namespace DevCraft.Cli.RepoGroups;

/// <summary>
/// Repo Groups: list, create, edit, delete, details, rescan, and lock or unlock (Beta 12 TASK-041, R4.1, R4.4; WI-143 R4).
/// Creating a group shows the scan the service runs at once; Rescan shows the full report. Locked groups are marked.
/// </summary>
public sealed class RepoGroupsMenu(CliSession session)
{
    public const string Title = "Repo Groups";
    public const string Details = "Details";
    public const string Rescan = "Rescan Repos";
    public const string Edit = "Edit";
    public const string Delete = "Delete";
    public const string Lock = "Lock Repo Group";
    public const string Unlock = "Unlock Repo Group";
    public const string NoteKey = "note";
    public const string Back = "Back";

    public void Run()
    {
        while (true)
        {
            var groups = session.Call(ct => session.Client.GetRepoGroupsAsync(ct));
            if (!groups.IsSuccess)
            {
                session.Report(groups);
                return;
            }

            List<RepoGroup> list = groups.Value ?? [];
            NavigationResult choice = session.Console.NavigateList(new NavigationListOptions(
                Title,
                list.Select(g => new NavigationItem(g.Id.ToString(), Label(g))).ToList(),
                ["Each group is a folder of working copies. n creates a group, which is scanned at once."]));
            switch (choice.Intent)
            {
                case NavigationIntent.Back:
                    return;
                case NavigationIntent.New:
                    Create(list.Count);
                    break;
                case NavigationIntent.Open when list.FirstOrDefault(g => g.Id.ToString() == choice.ItemId) is { } group:
                    Actions(group);
                    break;
            }
        }
    }

    private static string Label(RepoGroup group) =>
        $"{group.SortOrder}. {group.Name}  {group.Path}{(group.ForPrs ? "  [For PRs]" : "")}{(group.IsLocked ? "  [Locked]" : "")}";

    private void Create(int nextOrder)
    {
        RepoGroup? group = Form("New Repo Group", new RepoGroup { SortOrder = nextOrder });
        if (group is null)
        {
            return;
        }

        var created = session.Call(ct => session.Client.CreateRepoGroupAsync(group, ct));
        session.Report(created, $"Repo Group {group.Name} created.");
        if (created.IsSuccess)
        {
            ScanReportWriter.Write(session.Console, created.Value?["scan"] as JsonObject);
        }
    }

    private void Actions(RepoGroup group)
    {
        switch (session.Console.Select(group.Name, [Details, Rescan, Edit, Delete, group.IsLocked ? Unlock : Lock, Back]))
        {
            case Lock:
                LockGroup(group);
                break;
            case Unlock:
                if (session.Confirm($"Unlock Repo Group {group.Name}? It becomes eligible for new work on the next automation pass."))
                {
                    session.Report(session.Call(ct => session.Client.UnlockRepoGroupAsync(group.Id, ct)), $"Repo Group {group.Name} unlocked.");
                }

                break;
            case Details:
                new RepoGroupDetailScreen(session).Run(group.Id);
                break;
            case Rescan:
                var report = session.Console.RunStatus($"Scanning {group.Path}...", () => session.Call(ct => session.Client.RescanRepoGroupAsync(group.Id, ct)));
                session.Report(report);
                if (report.IsSuccess)
                {
                    ScanReportWriter.Write(session.Console, report.Value);
                }

                break;
            case Edit:
                if (Form($"Edit Repo Group {group.Name}", group) is { } edited)
                {
                    session.Report(session.Call(ct => session.Client.UpdateRepoGroupAsync(edited, ct)), $"Repo Group {edited.Name} saved.");
                }

                break;
            case Delete:
                if (session.Confirm($"Delete repo group {group.Name}?"))
                {
                    session.Report(session.Call(ct => session.Client.DeleteRepoGroupAsync(group.Id, ct)), $"Repo Group {group.Name} deleted.");
                }

                break;
        }
    }

    /// <summary>Lock asks for an optional note in a pre-filled form; saving the form is the confirmation (WI-143 R4.2).</summary>
    private void LockGroup(RepoGroup group)
    {
        FieldEditResult result = session.Console.EditFields(new FieldEditOptions(
            $"Lock Repo Group {group.Name}{Environment.NewLine}No new work is assigned to it until it is unlocked; work already in it keeps its copies.",
            [new FieldEditField(NoteKey, "Note (optional)", group.LockNote ?? "")]));
        if (!result.Saved)
        {
            session.Console.WriteStatus("Not locked.");
            return;
        }

        string note = result.Values.GetValueOrDefault(NoteKey, "").Trim();
        session.Report(session.Call(ct => session.Client.LockRepoGroupAsync(group.Id, note.Length == 0 ? null : note, ct)), $"Repo Group {group.Name} locked.");
    }

    /// <summary>The four fields the UI edits, pre-filled; null when cancelled or invalid.</summary>
    private RepoGroup? Form(string title, RepoGroup current)
    {
        FieldEditResult result = session.Console.EditFields(new FieldEditOptions(title,
        [
            new FieldEditField("name", "Name", current.Name, Required: true),
            new FieldEditField("path", "Path", current.Path, Required: true),
            new FieldEditField("sortOrder", "Sort order", current.SortOrder.ToString(CultureInfo.InvariantCulture)),
            new FieldEditField("forPrs", "For pull requests (yes or no)", current.ForPrs ? "yes" : "no"),
        ]));
        if (!result.Saved)
        {
            return null;
        }

        string name = result.Values.GetValueOrDefault("name", "").Trim();
        string path = result.Values.GetValueOrDefault("path", "").Trim();
        if (name.Length == 0 || path.Length == 0)
        {
            session.Console.WriteStatus("A name and a path are required; nothing was saved.");
            return null;
        }

        string order = result.Values.GetValueOrDefault("sortOrder", "").Trim();
        if (!int.TryParse(order.Length == 0 ? "0" : order, NumberStyles.Integer, CultureInfo.InvariantCulture, out int sortOrder))
        {
            session.Console.WriteStatus($"Sort order must be a whole number, not \"{order}\"; nothing was saved.");
            return null;
        }

        return new RepoGroup
        {
            Id = current.Id,
            Name = name,
            Path = path,
            SortOrder = sortOrder,
            ForPrs = YesNo(result.Values.GetValueOrDefault("forPrs", "")),
        };
    }

    internal static bool YesNo(string value) =>
        value.Trim().ToLowerInvariant() is "yes" or "y" or "true" or "1";
}
