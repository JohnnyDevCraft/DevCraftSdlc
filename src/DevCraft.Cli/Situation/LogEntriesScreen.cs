using DevCraft.Cli.Assist;
using DevCraft.Cli.Menus;
using DevCraft.Cli.Navigation;
using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Automation;
using DevCraft.Core.Domain;

namespace DevCraft.Cli.Situation;

/// <summary>
/// Situational Awareness > Manage Log Entries (TASK-081): list with search and date filter, create, edit, delete and AI
/// Assist. Each row shows its summarized state: Yes, Legacy (v1) or blank.
/// </summary>
public sealed class LogEntriesScreen(CliSession session)
{
    public const string Edit = "Edit";
    public const string Delete = "Delete";
    public const string Back = "Back";

    private SituationQuery _filter = new();

    public void Run()
    {
        while (true)
        {
            var entries = session.Call(ct => session.Client.GetLogEntriesAsync(_filter, ct));
            if (!entries.IsSuccess)
            {
                session.Report(entries);
                return;
            }

            List<SALogEntry> list = entries.Value ?? [];
            string? note = SituationFilterForm.Note(_filter);
            NavigationResult result = session.Console.NavigateList(new NavigationListOptions("Log Entries",
                list.Select(e => new NavigationItem(e.Id.ToString(), Label(e))).ToList(),
                note is null ? null : [note],
                "Arrows move, Space or Enter opens, r refreshes, / search and dates, n new entry, Esc back"));
            switch (result.Intent)
            {
                case NavigationIntent.Back:
                    return;
                case NavigationIntent.New:
                    Create();
                    break;
                case NavigationIntent.Filter:
                    ChangeFilter();
                    break;
                case NavigationIntent.Open when list.FirstOrDefault(e => e.Id.ToString() == result.ItemId) is { } entry:
                    Open(entry);
                    break;
            }
        }
    }

    public static string Label(SALogEntry entry)
    {
        string state = RolledUpState.Of(entry.SummaryId, entry.LegacySummarized);
        string text = $"{SituationDates.Minute(entry.LogDate)}  {entry.ContextType,-11}  {SituationDates.Preview(entry.Contents)}";
        return state.Length == 0 ? text : $"{text}  {state}";
    }

    private void ChangeFilter()
    {
        FieldEditResult form = session.Console.EditFields(SituationFilterForm.Options("Search Log Entries", _filter));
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

    private void Create()
    {
        DateTime now = DateTime.UtcNow;
        FieldEditResult form = session.Console.EditFields(LogEntryForm.Options("New Log Entry", null, now));
        if (!form.Saved)
        {
            return;
        }

        var entry = new SALogEntry();
        if (LogEntryForm.Apply(form.Values, entry, now) is { } error)
        {
            session.Console.WriteStatus(error + " Nothing was saved.");
            return;
        }

        session.Report(session.Call(ct => session.Client.CreateLogEntryAsync(entry, ct)), "Log entry added.");
    }

    private void Open(SALogEntry entry)
    {
        while (true)
        {
            session.Console.WriteStatus($"{SituationDates.Minute(entry.LogDate)}  {entry.ContextType}");
            session.Console.WriteStatus($"Summarized: {RolledUpState.Of(entry.SummaryId, entry.LegacySummarized)}");
            session.Console.WriteStatus(entry.Contents);
            string choice = session.Console.Select(SituationDates.Preview(entry.Contents, 50), [Edit, Delete, AssistAction.Label, Back]);
            switch (choice)
            {
                case Edit:
                    entry = EditEntry(entry);
                    break;
                case Delete:
                    if (session.Confirm("Delete this log entry?"))
                    {
                        session.Report(session.Call(ct => session.Client.DeleteLogEntryAsync(entry.Id, ct)), "Deleted.");
                        return;
                    }

                    break;
                case AssistAction.Label:
                    new AssistAction(session).Run(AssistTargetType.LogEntry, entry.Id);
                    break;
                default:
                    return;
            }
        }
    }

    private SALogEntry EditEntry(SALogEntry entry)
    {
        DateTime now = DateTime.UtcNow;
        FieldEditResult form = session.Console.EditFields(LogEntryForm.Options("Edit Log Entry", entry, now));
        if (!form.Saved)
        {
            return entry;
        }

        TextEditResult contents = session.Console.EditText(new TextEditOptions("Edit log entry contents", entry.Contents));
        if (!contents.Saved)
        {
            session.Console.WriteStatus("Nothing was saved.");
            return entry;
        }

        var edited = new SALogEntry { Id = entry.Id, SummaryId = entry.SummaryId, LegacySummarized = entry.LegacySummarized };
        if (LogEntryForm.Apply(form.Values, edited, now, contents.Text) is { } error)
        {
            session.Console.WriteStatus(error + " Nothing was saved.");
            return entry;
        }

        var result = session.Call(ct => session.Client.UpdateLogEntryAsync(edited, ct));
        session.Report(result, "Saved.");
        return result.IsSuccess ? result.Value ?? edited : entry;
    }
}
