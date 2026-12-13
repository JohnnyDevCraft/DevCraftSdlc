using DevCraft.Cli.Menus;
using DevCraft.Cli.Navigation;
using DevCraft.Core.Api;
using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Workflow;

namespace DevCraft.Cli.Board;

/// <summary>
/// The Board as a list of feature cards, not Kanban (Beta 12 TASK-022, R2.1 to R2.3): name, status, project, work item
/// and the UI's six badges per row; <c>t</c> shows or hides Complete and Canceled; <c>/</c> filters by project and work
/// item inside the launch scope; <c>r</c> refreshes; the loop errors show above the cards. The board is fetched again
/// on every pass, so it refreshes after each action.
/// </summary>
public sealed class BoardScreen(FeatureTools tools) : ICliSection
{
    public const string Title = "Board";
    public const string FilterByProject = "By project";
    public const string FilterByWorkItem = "By work item";
    public const string ClearFilters = "Clear filters";
    public const string Back = "Back";
    public const string Hints = "Arrows move, Space or Enter opens the card, t shows or hides Complete and Canceled, / filters, r refreshes, Esc back";
    public const string NewHint = "Create work items from Work Items > Create Work Item (or the UI)";

    public void Run(CliSession session)
    {
        bool includeClosed = false;
        BoardFilter filter = BoardFilter.None;
        while (true)
        {
            ApiResult<BoardResponse> board = session.Call(ct => session.Client.GetBoardAsync(includeClosed, ct));
            if (!board.IsSuccess || board.Value is null)
            {
                session.Report(board);
                return;
            }

            List<FeatureCard> inScope = InScope(board.Value, session);
            List<FeatureCard> shown = inScope.Where(filter.Matches).ToList();

            NavigationResult result = session.Console.NavigateList(new NavigationListOptions(
                Title,
                shown.Select(c => new NavigationItem(c.Id.ToString(), Label(c))).ToList(),
                Notes(board.Value, includeClosed, filter),
                Hints));

            switch (result.Intent)
            {
                case NavigationIntent.Back:
                    return;
                case NavigationIntent.Toggle:
                    includeClosed = !includeClosed;
                    break;
                case NavigationIntent.Filter:
                    filter = ChooseFilter(session, inScope, filter);
                    break;
                case NavigationIntent.New:
                    session.Console.WriteStatus(NewHint);
                    break;
                case NavigationIntent.Open when shown.FirstOrDefault(c => c.Id.ToString() == result.ItemId) is { } card:
                    new CardMenu(session, tools).Run(card);
                    break;
            }
        }
    }

    /// <summary>One row: name, status, project, work item and the badges the UI's feature card shows.</summary>
    public static string Label(FeatureCard card)
    {
        List<string> badges = Badges(card);
        string label = $"{card.Name} | {card.Status} | {card.Project.Name} | {card.WorkItem.TitleId} {card.WorkItem.Name}";
        return badges.Count == 0 ? label : $"{label} | {string.Join(" ", badges.Select(b => $"[{b}]"))}";
    }

    /// <summary>The blocked reason and the six badges, with the UI's rules and words (feature-card.component.ts).</summary>
    public static List<string> Badges(FeatureCard card)
    {
        List<string> badges = [];
        if (card.BlockedReason is { } reason)
        {
            badges.Add(BlockedState.Label(reason));
        }

        if (card.LocalOnly)
        {
            badges.Add(WorkItems.WorkItemDetailText.LocalOnlyLabel);
        }

        // The service's own words (WI-145 R6): the CLI has no text of its own for a merge status.
        if (card.AutoMerge?.Reason is { } merge)
        {
            badges.Add(merge);
        }

        if (card.IsActive)
        {
            badges.Add("Running");
        }

        if (card.RunRequested && !card.IsActive)
        {
            badges.Add("Run requested");
        }

        if (card.WaitingForOperator)
        {
            badges.Add("Waiting for operator");
        }

        if (card.WaitingForCopy)
        {
            badges.Add("Waiting for a working copy");
        }

        if (card.NoAgent)
        {
            badges.Add("No agent");
        }

        if (card.WaitingForSlot)
        {
            badges.Add("Waiting for a slot");
        }

        return badges;
    }

    /// <summary>Every card in column order; in project scope only that project's cards (R1.5).</summary>
    private static List<FeatureCard> InScope(BoardResponse board, CliSession session) =>
        board.Columns.SelectMany(c => c.Cards)
            .Where(c => session.Scope.IsGlobal || c.Project.Id == session.Scope.ProjectId)
            .ToList();

    private static List<string> Notes(BoardResponse board, bool includeClosed, BoardFilter filter)
    {
        List<string> notes =
        [
            includeClosed ? "Complete and Canceled shown (t hides them)" : "Complete and Canceled hidden (t shows them)",
        ];

        if (filter.Note() is { } note)
        {
            notes.Add(note);
        }

        IReadOnlyList<string> errors = board.Report?.Errors ?? [];
        if (errors.Count > 0)
        {
            notes.Add("Loop errors");
            notes.AddRange(errors.Select(e => $"  - {e}"));
        }

        return notes;
    }

    private static BoardFilter ChooseFilter(CliSession session, List<FeatureCard> inScope, BoardFilter filter)
    {
        string kind = session.Console.Select("Filter the board", [FilterByProject, FilterByWorkItem, ClearFilters, Back]);
        if (kind == ClearFilters)
        {
            return BoardFilter.None;
        }

        if (kind == FilterByProject)
        {
            List<(Guid Id, string Label)> projects = Distinct(inScope.Select(c => (c.Project.Id, c.Project.Name)));
            return Pick(session, "Show which project?", projects) is { } project
                ? filter with { ProjectId = project.Id, ProjectLabel = project.Label }
                : filter;
        }

        if (kind == FilterByWorkItem)
        {
            List<(Guid Id, string Label)> items = Distinct(inScope.Select(c => (c.WorkItem.Id, WorkItemLabel(c.WorkItem))));
            return Pick(session, "Show which work item?", items) is { } item
                ? filter with { WorkItemId = item.Id, WorkItemLabel = item.Label }
                : filter;
        }

        return filter;
    }

    private static string WorkItemLabel(CardWorkItem item) => $"{item.TitleId} {item.Name}";

    /// <summary>One entry per id; a repeated label gets a short id so every choice is distinct.</summary>
    private static List<(Guid Id, string Label)> Distinct(IEnumerable<(Guid Id, string Label)> rows)
    {
        List<(Guid Id, string Label)> unique = rows.DistinctBy(r => r.Id).ToList();
        return unique
            .Select(r => unique.Count(o => o.Label == r.Label) > 1 ? (r.Id, $"{r.Label} ({r.Id.ToString()[..8]})") : r)
            .OrderBy(r => r.Item2, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static (Guid Id, string Label)? Pick(CliSession session, string title, List<(Guid Id, string Label)> rows)
    {
        string choice = session.Console.Select(title, [.. rows.Select(r => r.Label), Back]);
        return choice == Back ? null : rows.First(r => r.Label == choice);
    }
}
