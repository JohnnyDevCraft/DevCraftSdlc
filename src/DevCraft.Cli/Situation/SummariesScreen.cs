using DevCraft.Cli.Assist;
using DevCraft.Cli.Menus;
using DevCraft.Cli.Navigation;
using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Automation;
using DevCraft.Core.Domain;

namespace DevCraft.Cli.Situation;

/// <summary>
/// Situational Awareness > Manage Summaries (TASK-082): list with search and date filter, view the full contents with
/// coverage, rolled-up state and the level's latest summarize run, edit contents only, drill into sources, AI Assist,
/// and (n) summarize a level.
/// </summary>
public sealed class SummariesScreen(CliSession session, SummaryType? level = null, IRunFollowWaiter? waiter = null)
{
    private SummaryType? _level = level;

    public const string EditContents = "Edit Contents";
    public const string Sources = "Sources";
    public const string Back = "Back";

    private SituationQuery _filter = new();

    public void Run()
    {
        while (true)
        {
            var summaries = session.Call(ct => session.Client.GetSummariesAsync(_filter, ct));
            if (!summaries.IsSuccess)
            {
                session.Report(summaries);
                return;
            }

            List<LogSummary> list = (summaries.Value ?? []).Where(s => _level is null || s.SummaryType == _level).ToList();
            string? note = SituationFilterForm.Note(_filter);
            NavigationResult result = session.Console.NavigateList(new NavigationListOptions(_level is null ? "Summaries" : $"{_level} Summaries",
                list.Select(s => new NavigationItem(s.Id.ToString(), Label(s))).ToList(),
                note is null ? null : [note],
                "Arrows move, Space or Enter opens, r refreshes, / search and dates, n summarize a level, Esc back"));
            switch (result.Intent)
            {
                case NavigationIntent.Back:
                    return;
                case NavigationIntent.New:
                    if (new SummarizeScreen(session, waiter ?? new ConsoleRunFollowWaiter()).Run() is { } summarized)
                    {
                        _level = summarized;
                    }

                    break;
                case NavigationIntent.Filter:
                    ChangeFilter();
                    break;
                case NavigationIntent.Open when list.FirstOrDefault(s => s.Id.ToString() == result.ItemId) is { } summary:
                    View(summary);
                    break;
            }
        }
    }

    public static string Label(LogSummary summary)
    {
        string state = RolledUpState.Of(summary.SummaryId, summary.LegacySummarized);
        string text = $"{SituationDates.Day(summary.DateCreated)}  {summary.SummaryType,-9}  {Covers(summary),-24}  {SituationDates.Preview(summary.Contents, 50)}";
        return state.Length == 0 ? text : $"{text}  {state}";
    }

    private static string Covers(LogSummary summary) =>
        summary.CoveredFrom is null ? "" : $"{SituationDates.Day(summary.CoveredFrom)} to {SituationDates.Day(summary.CoveredTo)}";

    private void ChangeFilter()
    {
        FieldEditResult form = session.Console.EditFields(SituationFilterForm.Options("Search Summaries", _filter));
        if (!form.Saved)
        {
            return;
        }

        var (query, error) = SituationFilterForm.Read(form.Values);
        if (error is not null)
        {
            session.Console.WriteStatus(error);
            return;
        }

        _filter = query!;
    }

    private void View(LogSummary summary)
    {
        while (true)
        {
            var runs = session.Call(ct => session.Client.GetRunsAsync(cancellationToken: ct));
            session.Console.WriteStatus($"Type: {summary.SummaryType}");
            session.Console.WriteStatus($"Created: {SituationDates.Day(summary.DateCreated)}");
            session.Console.WriteStatus($"Covers: {(Covers(summary) is { Length: > 0 } covers ? covers : "not recorded")}");
            session.Console.WriteStatus($"Rolled up: {RolledUpState.Of(summary.SummaryId, summary.LegacySummarized)}");
            session.Console.WriteStatus(runs.IsSuccess
                ? $"Latest {summary.SummaryType} summarize run: {LatestSummaryRun.Describe(LatestSummaryRun.Of(runs.Value ?? [], summary.SummaryType))}"
                : $"Latest {summary.SummaryType} summarize run: unavailable ({runs.Message})");
            session.Console.WriteStatus(summary.Contents);

            string choice = session.Console.Select($"{summary.SummaryType} summary {SituationDates.Day(summary.DateCreated)}",
                [EditContents, Sources, AssistAction.Label, Back]);
            switch (choice)
            {
                case EditContents:
                    summary = Edit(summary);
                    break;
                case Sources:
                    ShowSources(summary);
                    break;
                case AssistAction.Label:
                    new AssistAction(session).Run(AssistTargetType.Summary, summary.Id);
                    break;
                default:
                    return;
            }
        }
    }

    /// <summary>Changes the contents only; the stored type goes back unchanged (AN-14).</summary>
    private LogSummary Edit(LogSummary summary)
    {
        TextEditResult edit = session.Console.EditText(new TextEditOptions($"Edit {summary.SummaryType} summary", summary.Contents));
        if (!edit.Saved || edit.Text == summary.Contents)
        {
            return summary;
        }

        var edited = new LogSummary
        {
            Id = summary.Id,
            Contents = edit.Text,
            SummaryType = summary.SummaryType,
            DateCreated = summary.DateCreated,
            SummaryId = summary.SummaryId,
            CoveredFrom = summary.CoveredFrom,
            CoveredTo = summary.CoveredTo,
            LegacySummarized = summary.LegacySummarized,
        };
        var result = session.Call(ct => session.Client.UpdateSummaryAsync(edited, ct));
        session.Report(result, "Saved.");
        return result.IsSuccess ? edited : summary;
    }

    /// <summary>The records this summary was built from: entries by <c>?summaryId=</c>, plus child summaries.</summary>
    private void ShowSources(LogSummary summary)
    {
        while (true)
        {
            var parent = new SituationQuery(SummaryId: summary.Id);
            var children = session.Call(ct => session.Client.GetSummariesAsync(parent, ct));
            var entries = session.Call(ct => session.Client.GetLogEntriesAsync(parent, ct));
            if (!children.IsSuccess || !entries.IsSuccess)
            {
                session.Report(children.IsSuccess ? entries : children);
                return;
            }

            List<LogSummary> childList = children.Value ?? [];
            List<SALogEntry> entryList = entries.Value ?? [];
            List<NavigationItem> items =
            [
                .. childList.Select(s => new NavigationItem(s.Id.ToString(), Label(s))),
                .. entryList.Select(e => new NavigationItem(e.Id.ToString(), LogEntriesScreen.Label(e))),
            ];
            NavigationResult result = session.Console.NavigateList(new NavigationListOptions($"Sources of the {summary.SummaryType} summary {SituationDates.Day(summary.DateCreated)}", items,
                Hints: "Arrows move, Space or Enter opens, r refreshes, Esc back"));
            if (result.Intent == NavigationIntent.Back)
            {
                return;
            }

            if (result.Intent != NavigationIntent.Open)
            {
                continue;
            }

            if (childList.FirstOrDefault(s => s.Id.ToString() == result.ItemId) is { } child)
            {
                View(child);
            }
            else if (entryList.FirstOrDefault(e => e.Id.ToString() == result.ItemId) is { } entry)
            {
                session.Console.WriteStatus($"{SituationDates.Minute(entry.LogDate)}  {entry.ContextType}");
                session.Console.WriteStatus(entry.Contents);
                session.Console.WaitForEnter("Press Enter to return to the sources");
            }
        }
    }
}
