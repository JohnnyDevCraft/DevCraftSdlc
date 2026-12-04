using DevCraft.Core.Configuration;
using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using DevCraft.Core.Situation;

namespace DevCraft.Core.Migration;

/// <summary>
/// Writes Version 1 people, log entries and summaries into the database, shared by the file import and the MongoDB path of
/// <c>devcraft migrate</c> (R7.9 to R7.12, R7.15, TASK-072). Rows keep stable ids; existing rows are never overwritten.
/// A row the source marks compressed is stored, or marked, as summarized in Version 1 with its source unknown, so
/// summarize never takes it again. No parent summary is created or guessed.
/// </summary>
public sealed class V1SituationRowMapper(DevCraftDbContext db, string? scale)
{
    private readonly string _scale = SituationSettings.NormalizeScale(scale);

    /// <summary>Applies every row, saves, and returns <paramref name="report"/> (a new one when null) with the counts.</summary>
    public V1SituationReport Apply(V1SituationRows rows, V1SituationReport? report = null)
    {
        report ??= new V1SituationReport();
        report.Scale = _scale;
        foreach (var person in rows.People)
        {
            ApplyPerson(person, report);
        }

        foreach (var entry in rows.LogEntries)
        {
            ApplyEntry(entry, report);
        }

        CountUnconsumed(rows.Summaries, report);
        foreach (var summary in rows.Summaries)
        {
            ApplySummary(summary, report);
        }

        db.SaveChanges();
        return report;
    }

    /// <summary>The summary type a Version 1 type name stands for, or null when it has no Version 2 match.</summary>
    public static SummaryType? SummaryTypeOf(string? name) => (name ?? "").Trim().ToLowerInvariant() switch
    {
        "day" or "daily" => SummaryType.Daily,
        "week" or "weekly" => SummaryType.Weekly,
        "sprint" => SummaryType.Sprint,
        "month" or "monthly" => SummaryType.Month,
        "quarter" or "quarterly" => SummaryType.Quarterly,
        "year" or "annual" or "annually" or "yearly" => SummaryType.Annually,
        _ => null,
    };

    private void ApplyPerson(V1PersonRow row, V1SituationReport report)
    {
        var derived = string.IsNullOrWhiteSpace(row.RowId);
        var id = V1ProjectImporter.StableId(derived ? $"person|{row.FirstName}|{row.LastName}|{row.Email}" : row.RowId!);
        if (derived)
        {
            report.DerivedIds++;
        }

        var exists = db.People.Find(id) is not null
                     || (derived && db.People.Local.Concat(db.People.Where(p => p.FirstName == row.FirstName && p.LastName == row.LastName))
                         .Any(p => p.FirstName == row.FirstName && p.LastName == row.LastName && p.EmailAddress == row.Email));
        if (exists)
        {
            report.Skipped++;
            return;
        }

        db.People.Add(new Person
        {
            Id = id,
            FirstName = row.FirstName,
            LastName = row.LastName,
            EmailAddress = row.Email,
            CellPhone = row.Phone,
            Company = row.Organization,
            Division = row.AssignedTeam,
            Role = row.JobTitle,
            Relationship = row.Relation,
            Active = !string.Equals(row.Status, "INACTIVE", StringComparison.OrdinalIgnoreCase),
            InactiveDate = row.InactiveDate,
        });
        report.PeopleAdded++;
    }

    private void ApplyEntry(V1SituationRow row, V1SituationReport report)
    {
        var date = Utc(row.Date);
        var derived = string.IsNullOrWhiteSpace(row.RowId);
        var id = V1ProjectImporter.StableId(derived ? $"entry|{Key(date)}|{row.Text}" : row.RowId!);
        if (derived)
        {
            report.DerivedIds++;
        }

        var existing = db.SALogEntries.Find(id);
        if (existing is null && derived)
        {
            existing = db.SALogEntries.Local.Concat(db.SALogEntries.Where(e => e.Contents == row.Text).AsEnumerable())
                .FirstOrDefault(e => e.Contents == row.Text && SameDate(e.LogDate, date));
        }

        if (existing is not null)
        {
            Reconcile(row.Compressed, existing.SummaryId, existing.LegacySummarized, () => existing.LegacySummarized = true,
                $"Log entry {existing.Id} ({existing.LogDate:yyyy-MM-dd})", report);
            return;
        }

        db.SALogEntries.Add(new SALogEntry
        {
            Id = id,
            LogDate = date ?? DateTime.UtcNow,
            Contents = row.Text,
            ContextType = ContextOf(row.Type),
            LegacySummarized = row.Compressed,
        });
        report.LogEntriesAdded++;
    }

    private void ApplySummary(V1SituationRow row, V1SituationReport report)
    {
        var type = SummaryTypeOf(row.Type);
        if (type is null)
        {
            report.Errors.Add($"Summary {row.RowId ?? "(no RowId)"}: type '{row.Type}' has no Version 2 match; skipped.");
            return;
        }

        var date = Utc(row.Date);
        var derived = string.IsNullOrWhiteSpace(row.RowId);
        var id = V1ProjectImporter.StableId(derived ? $"summary|{type}|{Key(date)}|{row.Text}" : row.RowId!);
        if (derived)
        {
            report.DerivedIds++;
        }

        var existing = db.LogSummaries.Find(id);
        if (existing is null && derived)
        {
            existing = db.LogSummaries.Local.Concat(db.LogSummaries.Where(s => s.Contents == row.Text && s.SummaryType == type).AsEnumerable())
                .FirstOrDefault(s => s.Contents == row.Text && s.SummaryType == type && SameDate(s.DateCreated, date));
        }

        if (existing is not null)
        {
            Reconcile(row.Compressed, existing.SummaryId, existing.LegacySummarized, () => existing.LegacySummarized = true,
                $"{existing.SummaryType} summary {existing.Id} ({existing.DateCreated:yyyy-MM-dd})", report);
            return;
        }

        db.LogSummaries.Add(new LogSummary
        {
            Id = id,
            DateCreated = date ?? DateTime.UtcNow,
            Contents = row.Text,
            SummaryType = type.Value,
            LegacySummarized = row.Compressed,
        });
        report.SummariesAdded++;
    }

    /// <summary>The rules for a row that already exists (TASK-072): mark, keep a real rollup, or skip.</summary>
    private static void Reconcile(bool compressed, Guid? summaryId, bool marked, Action mark, string label, V1SituationReport report)
    {
        if (compressed && summaryId is not null)
        {
            report.AlreadyRolledUp++;
            report.AlreadyRolledUpRecords.Add(label);
        }
        else if (compressed && !marked)
        {
            mark();
            report.MarkedLegacy++;
        }
        else
        {
            report.Skipped++;
        }
    }

    /// <summary>Uncompressed summaries no level of the scale consumes (orphans), and those of the terminal top level (AN-19).</summary>
    private void CountUnconsumed(IEnumerable<V1SituationRow> summaries, V1SituationReport report)
    {
        var levels = SummaryLevels.For(_scale);
        var consumed = levels.Select(l => SummaryLevels.SourceOf(l, _scale)).OfType<SummaryType>().ToHashSet();
        var top = levels[^1];
        foreach (var type in summaries.Where(s => !s.Compressed).Select(s => SummaryTypeOf(s.Type)).OfType<SummaryType>())
        {
            if (type == top)
            {
                report.TopLevelSummaries++;
            }
            else if (!consumed.Contains(type))
            {
                report.OrphanSummaries++;
            }
        }
    }

    private static LogContext ContextOf(string? type) =>
        !string.IsNullOrWhiteSpace(type) && !int.TryParse(type, out _) && Enum.TryParse<LogContext>(type.Trim(), ignoreCase: true, out var context)
            ? context
            : LogContext.General;

    private static DateTime? Utc(DateTime? value) => value switch
    {
        null => null,
        { Kind: DateTimeKind.Local } local => local.ToUniversalTime(),
        { Kind: DateTimeKind.Unspecified } unspecified => DateTime.SpecifyKind(unspecified, DateTimeKind.Utc),
        { } utc => utc,
    };

    /// <summary>
    /// Whether a stored date matches a RowId-less row's date (R7.11): within a microsecond, because MySQL
    /// <c>datetime(6)</c> drops (or rounds) the seventh fractional digit. A date-less row matches any date, because
    /// beta.11 stored such rows with the import time; its kind and contents alone identify it.
    /// </summary>
    private static bool SameDate(DateTime stored, DateTime? date) =>
        date is null || Math.Abs(stored.Ticks - date.Value.Ticks) < TimeSpan.TicksPerMicrosecond;

    private static string Key(DateTime? date) => date?.ToString("O") ?? "";
}
