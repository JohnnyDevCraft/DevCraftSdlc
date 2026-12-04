using DevCraft.Cli.Menus;
using DevCraft.Cli.Navigation;
using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Domain;

namespace DevCraft.Cli.WorkItems;

/// <summary>
/// The Work Item list: number, name, system, status with the running badge, automation, feature count and created date,
/// with search on name and number and filters for status, system and automation. In project scope the service filters
/// by Project, which keeps multi-project items (Beta 12 TASK-034, R3.2, R3.3, R1.5).
/// </summary>
public sealed class WorkItemListScreen(CliSession session)
{
    public const string Title = "Work Items";
    public const string FilterTitle = "Search and filter";
    public const string Search = "Search name or number";
    public const string ByStatus = "Filter by status";
    public const string BySystem = "Filter by system";
    public const string ByAutomation = "Filter by automation";
    public const string Clear = "Clear search and filters";
    public const string Done = "Done";
    public const string Any = "Any";
    public const string SearchKey = "search";

    private string _search = "";
    private string? _status;
    private string? _system;
    private string? _automation;

    public void Show()
    {
        while (true)
        {
            var result = session.Call(ct => session.Client.GetWorkItemsAsync(session.Scope.ProjectId, ct));
            if (!result.IsSuccess)
            {
                session.Report(result);
                return;
            }

            var rows = (result.Value ?? []).Where(Matches).ToList();
            var choice = session.Console.NavigateList(new NavigationListOptions(
                session.Scope.IsGlobal ? Title : $"{Title} - {session.Scope.ProjectName}",
                rows.Select(w => new NavigationItem(w.Id.ToString(), Label(w))).ToList(),
                Notes()));

            switch (choice.Intent)
            {
                case NavigationIntent.Open when Guid.TryParse(choice.ItemId, out var id):
                    new WorkItemDetailScreen(session).Show(id);
                    break;
                case NavigationIntent.Filter:
                    EditFilters();
                    break;
                case NavigationIntent.New:
                    if (new WorkItemEditor(session).Create() is { } created)
                    {
                        new WorkItemDetailScreen(session).Show(created);
                    }

                    break;
                case NavigationIntent.Back:
                    return;
            }
        }
    }

    /// <summary>One row: number, name, system, status and running badge, automation, feature count, created date.</summary>
    public static string Label(WorkItemSummary w)
    {
        var badge = string.IsNullOrWhiteSpace(w.ActiveRunLabel) ? "" : $" [{w.ActiveRunLabel}]";
        var features = w.FeatureCount == 1 ? "1 feature" : $"{w.FeatureCount} features";
        return $"{w.TitleId} | {w.Name} | {w.System} | {w.Status}{badge} | {w.AutomationLevel} | {features} | {w.DateCreated.ToLocalTime():yyyy-MM-dd}";
    }

    private bool Matches(WorkItemSummary w)
    {
        var search = _search.Trim();
        var found = search.Length == 0
                    || w.Name.Contains(search, StringComparison.OrdinalIgnoreCase)
                    || w.TitleId.Contains(search, StringComparison.OrdinalIgnoreCase)
                    || w.DisplayNumber.Contains(search, StringComparison.OrdinalIgnoreCase)
                    || w.Number.ToString() == search;
        return found
               && (_status is null || w.Status.ToString() == _status)
               && (_system is null || w.System.ToString() == _system)
               && (_automation is null || w.AutomationLevel.ToString() == _automation);
    }

    private List<string> Notes()
    {
        List<string> notes = [];
        if (!session.Scope.IsGlobal)
        {
            notes.Add($"Work Items linked to {session.Scope.ProjectName}, including multi-project items.");
        }

        var filters = new[]
            {
                _search.Trim().Length > 0 ? $"Search: {_search.Trim()}" : null,
                _status is null ? null : $"Status: {_status}",
                _system is null ? null : $"System: {_system}",
                _automation is null ? null : $"Automation: {_automation}",
            }
            .OfType<string>()
            .ToList();
        if (filters.Count > 0)
        {
            notes.Add(string.Join("; ", filters));
        }

        return notes;
    }

    private void EditFilters()
    {
        while (true)
        {
            switch (session.Console.Select(FilterTitle, [Search, ByStatus, BySystem, ByAutomation, Clear, Done]))
            {
                case Search:
                    var edit = session.Console.EditFields(new FieldEditOptions(Search, [new FieldEditField(SearchKey, "Name or number", _search)]));
                    if (edit.Saved)
                    {
                        _search = edit.Values.TryGetValue(SearchKey, out var text) ? text : "";
                    }

                    break;
                case ByStatus:
                    _status = Pick("Status", Enum.GetNames<WorkItemStatus>());
                    break;
                case BySystem:
                    _system = Pick("System", Enum.GetNames<WorkItemSystem>());
                    break;
                case ByAutomation:
                    _automation = Pick("Automation", Enum.GetNames<AutomationLevel>());
                    break;
                case Clear:
                    _search = "";
                    _status = _system = _automation = null;
                    break;
                default:
                    return;
            }
        }
    }

    private string? Pick(string title, IReadOnlyList<string> values)
    {
        var answer = session.Console.Select(title, [Any, .. values]);
        return answer == Any ? null : answer;
    }
}
