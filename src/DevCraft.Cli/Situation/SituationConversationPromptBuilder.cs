using System.Text;
using DevCraft.Core.Domain;

namespace DevCraft.Cli.Situation;

/// <summary>
/// The Situational Conversation prompt (TASK-084): the service's agent instructions text, then a snapshot of the
/// operator's situation read from the API. No file paths, no database details and no credentials.
/// </summary>
public static class SituationConversationPromptBuilder
{
    public const int RecentEntries = 30;
    public const int RecentSummaries = 10;

    public static string Build(string instructions, IReadOnlyList<Person> people, IReadOnlyList<SALogEntry> entries, IReadOnlyList<LogSummary> summaries)
    {
        var text = new StringBuilder();
        text.AppendLine(instructions.Trim());
        text.AppendLine();
        text.AppendLine("Situational conversation:");
        text.AppendLine("The operator wants to talk about their current situation. Below is a snapshot from DevCraft; read more through the DevCraft API when you need it.");
        text.AppendLine();
        text.AppendLine("People:");
        foreach (Person person in people.Where(p => p.Active))
        {
            text.AppendLine($"- {PeopleScreen.Label(person)}");
        }

        text.AppendLine();
        text.AppendLine($"Recent log entries not yet summarized (newest first, up to {RecentEntries}):");
        foreach (SALogEntry entry in entries.Where(e => e.SummaryId is null && !e.LegacySummarized).OrderByDescending(e => e.LogDate).Take(RecentEntries))
        {
            text.AppendLine($"- {SituationDates.Minute(entry.LogDate)} [{entry.ContextType}] {entry.Contents.ReplaceLineEndings(" ").Trim()}");
        }

        text.AppendLine();
        text.AppendLine($"Latest summaries (newest first, up to {RecentSummaries}):");
        foreach (LogSummary summary in summaries.OrderByDescending(s => s.DateCreated).Take(RecentSummaries))
        {
            text.AppendLine($"- {summary.SummaryType} {SituationDates.Day(summary.DateCreated)}: {summary.Contents.ReplaceLineEndings(" ").Trim()}");
        }

        return text.ToString().TrimEnd();
    }
}
