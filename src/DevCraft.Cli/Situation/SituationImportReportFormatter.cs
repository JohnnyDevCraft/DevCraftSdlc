using DevCraft.Core.Migration;

namespace DevCraft.Cli.Situation;

/// <summary>
/// The lines of a Version 1 situational awareness import report (TASK-075), shared by the CLI import screen and
/// <c>devcraft migrate</c> so both print the same report.
/// </summary>
public static class SituationImportReportFormatter
{
    /// <param name="report">The report.</param>
    /// <param name="includeErrors">False when the caller lists the errors elsewhere (migrate prints them under "Not migrated").</param>
    public static IReadOnlyList<string> Lines(V1SituationReport report, bool includeErrors = true)
    {
        var scale = string.IsNullOrWhiteSpace(report.Scale) ? "configured" : report.Scale;
        var lines = new List<string>
        {
            $"People added: {report.PeopleAdded}",
            $"Log entries added: {report.LogEntriesAdded}",
            $"Summaries added: {report.SummariesAdded}",
            $"Skipped (already imported): {report.Skipped}",
            $"Marked legacy (summarized in Version 1): {report.MarkedLegacy}",
            $"Already rolled up (link kept): {report.AlreadyRolledUp}",
        };
        lines.AddRange(report.AlreadyRolledUpRecords.Select(r => $"  - {r}"));
        lines.Add($"Derived ids (no Version 1 RowId): {report.DerivedIds}");
        lines.Add($"Summaries no level of the {scale} scale rolls up: {report.OrphanSummaries}");
        lines.Add($"Top level (terminal) summaries: {report.TopLevelSummaries}");
        if (includeErrors)
        {
            lines.Add($"Errors: {report.Errors.Count}");
            lines.AddRange(report.Errors.Select(e => $"  - {e}"));
        }

        return lines;
    }
}
