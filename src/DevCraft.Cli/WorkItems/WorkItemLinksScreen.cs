using DevCraft.Cli.Menus;
using DevCraft.Cli.Navigation;
using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Domain;

namespace DevCraft.Cli.WorkItems;

/// <summary>
/// A Work Item's Project links, changed one at a time through the per-link endpoints with their confirm fields; a change
/// that would cancel Features asks first. Links are locked while the Work Item is closed or WorkItem Init runs (Beta 12
/// TASK-036, R3.6, AN-02).
/// </summary>
public sealed class WorkItemLinksScreen(CliSession session)
{
    public const string Writes = "Writes";
    public const string ReferenceOnly = "Reference Only";
    public const string MakeReferenceOnly = "Make Reference Only";
    public const string MakeWrites = "Make Writes";
    public const string Remove = "Remove";
    public const string Back = "Back";
    public const string LinkKindTitle = "Link kind";
    public const string AddTitle = "Link a Project";
    public const string ClosedLock = "Project links are locked while the Work Item is closed.";
    public const string InitLock = "WorkItem Init is running; wait for it to finish.";
    public const string Empty = "No Projects linked yet. Link at least one before marking the Work Item Ready.";

    public void Manage(Guid workItemId)
    {
        while (true)
        {
            var detail = session.Call(ct => session.Client.GetWorkItemAsync(workItemId, ct));
            if (!detail.IsSuccess || detail.Value is null)
            {
                session.Report(detail);
                return;
            }

            var item = detail.Value;
            if (LockReason(item) is { } locked)
            {
                session.Console.WriteStatus(locked);
                return;
            }

            var choice = session.Console.NavigateList(new NavigationListOptions(
                $"Project links - {item.TitleId} {item.Name}",
                item.Projects.Select(l => new NavigationItem(l.ProjectId.ToString(), Label(l))).ToList(),
                item.Projects.Count == 0 ? [Empty] : null,
                "Arrows move, Space or Enter changes a link, n links a Project, Esc back"));

            switch (choice.Intent)
            {
                case NavigationIntent.New:
                    Add(item);
                    break;
                case NavigationIntent.Open when item.Projects.FirstOrDefault(l => l.ProjectId.ToString() == choice.ItemId) is { } link:
                    Change(item, link);
                    break;
                case NavigationIntent.Back:
                    return;
            }
        }
    }

    /// <summary>Why links cannot change now, or null: closed, or WorkItem Init running (the UI's lock).</summary>
    public static string? LockReason(WorkItemDetail item) =>
        item.Status is WorkItemStatus.Complete or WorkItemStatus.Canceled ? ClosedLock
        : item.InitRunning ? InitLock
        : null;

    public static string Label(WorkItemProjectLink link)
    {
        var marks = (link.AddedBy == "Agent" ? " (added by agent)" : "") + (link.ChangedByAgent ? " (changed by agent)" : "");
        return $"{link.Name} [{(link.Writes ? Writes : ReferenceOnly)}]{marks}";
    }

    private void Add(WorkItemDetail item)
    {
        var projects = session.Call(ct => session.Client.GetProjectsAsync(ct));
        if (!projects.IsSuccess)
        {
            session.Report(projects);
            return;
        }

        var available = (projects.Value ?? []).Where(p => item.Projects.All(l => l.ProjectId != p.Id)).OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToList();
        if (available.Count == 0)
        {
            session.Console.WriteStatus("Every Project is already linked.");
            return;
        }

        var choice = session.Console.NavigateList(new NavigationListOptions(AddTitle,
            available.Select(p => new NavigationItem(p.Id.ToString(), p.Name)).ToList(), null, "Arrows move, Space or Enter links, Esc back"));
        if (choice.Intent != NavigationIntent.Open || !Guid.TryParse(choice.ItemId, out var projectId))
        {
            return;
        }

        var writes = session.Console.Select(LinkKindTitle, [Writes, ReferenceOnly]) == Writes;
        var result = session.Call(ct => session.Client.AddWorkItemProjectAsync(item.Id, projectId, writes, session.Confirm, ct));
        session.Report(result, "Project linked.");
    }

    private void Change(WorkItemDetail item, WorkItemProjectLink link)
    {
        var toggle = link.Writes ? MakeReferenceOnly : MakeWrites;
        var action = session.Console.Select($"{link.Name} [{(link.Writes ? Writes : ReferenceOnly)}]", [toggle, Remove, Back]);
        if (action == toggle)
        {
            var result = session.Call(ct => session.Client.SetWorkItemProjectWritesAsync(item.Id, link.ProjectId, !link.Writes, session.Confirm, ct));
            session.Report(result, link.Writes ? $"{link.Name} is now Reference Only." : $"{link.Name} now Writes.");
        }
        else if (action == Remove)
        {
            var result = session.Call(ct => session.Client.RemoveWorkItemProjectAsync(item.Id, link.ProjectId, session.Confirm, ct));
            session.Report(result, $"{link.Name} unlinked.");
        }
    }
}
