using DevCraft.Core.Configuration;
using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using DevCraft.Core.Migration;

namespace DevCraft.Core.Tests;

/// <summary>The shared Version 1 situational mapping both import paths use (R7.9 to R7.12, R7.15, AN-13).</summary>
public sealed class V1SituationRowMapperTests : IDisposable
{
    private static readonly DateTime Day = new(2026, 10, 11, 21, 47, 34, DateTimeKind.Utc);
    private const string EntryRowId = "ea0213e26cdf4e1899971d83bef9f647";
    private const string SummaryRowId = "4e1a730699824ecfb9ff0863740aa5c7";
    private readonly TestDirectory _directory = new();
    private readonly DevCraftDbContext _db;

    public V1SituationRowMapperTests() => _db = _directory.CreateContext();

    private V1SituationReport Apply(params V1SituationRow[] entries) => Apply(entries, []);

    private V1SituationReport Apply(V1SituationRow[] entries, V1SituationRow[] summaries, V1PersonRow[]? people = null, string scale = SituationSettings.Weeks) =>
        new V1SituationRowMapper(_db, scale).Apply(new V1SituationRows(people ?? [], entries, summaries));

    private static V1SituationRow Entry(string? rowId, string text, bool compressed = false, string? type = null) => new(rowId, Day, text, type, compressed);

    private static V1SituationRow Summary(string? rowId, string text, string type, bool compressed = false) => new(rowId, Day, text, type, compressed);

    [Fact]
    public void NewCompressedInsertedWithMarker()
    {
        var report = Apply([Entry(EntryRowId, "Dinner.", compressed: true)], [Summary(SummaryRowId, "Week.", "week", compressed: true)]);

        Assert.Equal(1, report.LogEntriesAdded);
        Assert.Equal(1, report.SummariesAdded);
        Assert.True(_db.SALogEntries.Single().LegacySummarized);
        Assert.True(_db.LogSummaries.Single().LegacySummarized);
    }

    [Fact]
    public void ExistingCompressedUnlinkedGetsMarker()
    {
        Apply(Entry(EntryRowId, "Dinner."));
        Assert.False(_db.SALogEntries.Single().LegacySummarized);

        var report = Apply(Entry(EntryRowId, "Dinner.", compressed: true));

        Assert.Equal(1, report.MarkedLegacy);
        Assert.Equal(0, report.LogEntriesAdded);
        Assert.True(_db.SALogEntries.Single().LegacySummarized);
    }

    [Fact]
    public void ExistingCompressedRolledUpKeptAndReported()
    {
        Apply(Entry(EntryRowId, "Dinner."));
        var weekly = new LogSummary { SummaryType = SummaryType.Weekly, Contents = "Since rolled up" };
        _db.LogSummaries.Add(weekly);
        _db.SALogEntries.Single().Summary = weekly;
        _db.SaveChanges();

        var report = Apply(Entry(EntryRowId, "Dinner.", compressed: true));

        Assert.Equal(1, report.AlreadyRolledUp);
        Assert.Contains(report.AlreadyRolledUpRecords, r => r.Contains(V1ProjectImporter.StableId(EntryRowId).ToString()));
        Assert.Equal(0, report.MarkedLegacy);
        var entry = _db.SALogEntries.Single();
        Assert.Equal(weekly.Id, entry.SummaryId);
        Assert.False(entry.LegacySummarized);
    }

    [Fact]
    public void RepeatAddsNoDuplicates()
    {
        V1PersonRow[] people = [new("759912e5d20b426c82a1f45fe6c494d4", "Ada", "Lovelace", "ada@example.test", null, null, "ACTIVE", null, null, null, null)];
        Apply([Entry(EntryRowId, "Dinner.", compressed: true)], [Summary(SummaryRowId, "Week.", "week")], people);

        var second = Apply([Entry(EntryRowId, "Dinner.", compressed: true)], [Summary(SummaryRowId, "Week.", "week")], people);

        Assert.Equal(0, second.PeopleAdded + second.LogEntriesAdded + second.SummariesAdded + second.MarkedLegacy);
        Assert.Equal(3, second.Skipped);
        Assert.Single(_db.People);
        Assert.Single(_db.SALogEntries);
        Assert.Single(_db.LogSummaries);
    }

    [Fact]
    public void EditsSinceImportNotOverwritten()
    {
        Apply(Entry(EntryRowId, "Dinner."));
        _db.SALogEntries.Single().Contents = "Dinner with the team.";
        _db.SaveChanges();

        var report = Apply(Entry(EntryRowId, "Dinner."));

        Assert.Equal(1, report.Skipped);
        Assert.Equal("Dinner with the team.", _db.SALogEntries.Single().Contents);
    }

    [Fact]
    public void MissingRowIdGetsDeterministicIdAndIsIdempotent()
    {
        var first = Apply([Entry(null, "No id entry")], [Summary(null, "No id summary", "month")]);
        var ids = (_db.SALogEntries.Single().Id, _db.LogSummaries.Single().Id);

        var second = Apply([Entry(null, "No id entry")], [Summary(null, "No id summary", "month")]);

        Assert.Equal(2, first.DerivedIds);
        Assert.Equal(1, first.LogEntriesAdded);
        Assert.Equal(1, first.SummariesAdded);
        Assert.Equal(0, second.LogEntriesAdded + second.SummariesAdded);
        Assert.Equal(2, second.Skipped);
        Assert.Equal(ids, (_db.SALogEntries.Single().Id, _db.LogSummaries.Single().Id));
        Assert.Equal(V1ProjectImporter.StableId($"entry|{Day:O}|No id entry"), ids.Item1);
    }

    [Fact]
    public void MissingRowIdMatchesExistingBeta11RowByContent()
    {
        // beta.11 gave rows with no RowId a random id.
        _db.SALogEntries.Add(new SALogEntry { Id = Guid.NewGuid(), LogDate = Day, Contents = "Imported by beta.11" });
        _db.LogSummaries.Add(new LogSummary { Id = Guid.NewGuid(), DateCreated = Day, Contents = "Old summary", SummaryType = SummaryType.Weekly });
        _db.SaveChanges();

        var report = Apply([Entry(null, "Imported by beta.11", compressed: true)], [Summary(null, "Old summary", "week")]);

        Assert.Equal(0, report.LogEntriesAdded + report.SummariesAdded);
        Assert.Equal(1, report.MarkedLegacy);
        Assert.Equal(1, report.Skipped);
        Assert.Single(_db.SALogEntries);
        Assert.True(_db.SALogEntries.Single().LegacySummarized);
        Assert.Single(_db.LogSummaries);
    }

    [Fact]
    public void MissingRowIdSummaryOfAnotherTypeIsNotAMatch()
    {
        _db.LogSummaries.Add(new LogSummary { Id = Guid.NewGuid(), DateCreated = Day, Contents = "Same words", SummaryType = SummaryType.Weekly });
        _db.SaveChanges();

        var report = Apply([], [Summary(null, "Same words", "month")]);

        Assert.Equal(1, report.SummariesAdded);
        Assert.Equal(2, _db.LogSummaries.Count());
    }

    [Fact]
    public void MissingRowIdMatchesStoredDateAtMicrosecondPrecision()
    {
        // MySQL datetime(6) keeps six fractional digits; a v1 date with seven reads back one tick or more off.
        var precise = Day.AddTicks(1_234_567);
        var stored = Day.AddTicks(1_234_570);
        _db.SALogEntries.Add(new SALogEntry { Id = Guid.NewGuid(), LogDate = stored, Contents = "Seven digits" });
        _db.SaveChanges();

        var report = Apply(new V1SituationRow(null, precise, "Seven digits", null, false));

        Assert.Equal(0, report.LogEntriesAdded);
        Assert.Single(_db.SALogEntries);
    }

    [Fact]
    public void MissingRowIdAndDateMatchesExistingBeta11RowByContent()
    {
        // beta.11 stored a date-less row with a random id and the import time as its date.
        _db.SALogEntries.Add(new SALogEntry { Id = Guid.NewGuid(), LogDate = DateTime.UtcNow, Contents = "No date entry" });
        _db.LogSummaries.Add(new LogSummary { Id = Guid.NewGuid(), DateCreated = DateTime.UtcNow, Contents = "No date summary", SummaryType = SummaryType.Weekly });
        _db.SaveChanges();

        var report = Apply([new V1SituationRow(null, null, "No date entry", null, false)], [new V1SituationRow(null, null, "No date summary", "week", false)]);

        Assert.Equal(0, report.LogEntriesAdded + report.SummariesAdded);
        Assert.Single(_db.SALogEntries);
        Assert.Single(_db.LogSummaries);
    }

    [Theory]
    [InlineData("day", SummaryType.Daily)]
    [InlineData("Daily", SummaryType.Daily)]
    [InlineData("week", SummaryType.Weekly)]
    [InlineData("weekly", SummaryType.Weekly)]
    [InlineData("sprint", SummaryType.Sprint)]
    [InlineData("month", SummaryType.Month)]
    [InlineData("monthly", SummaryType.Month)]
    [InlineData("quarter", SummaryType.Quarterly)]
    [InlineData("quarterly", SummaryType.Quarterly)]
    [InlineData("year", SummaryType.Annually)]
    [InlineData("annual", SummaryType.Annually)]
    [InlineData("Annually", SummaryType.Annually)]
    public void TypeSynonymsUnified(string type, SummaryType expected)
    {
        var report = Apply([], [Summary(SummaryRowId, "S", type)]);

        Assert.Equal(1, report.SummariesAdded);
        Assert.Equal(expected, _db.LogSummaries.Single().SummaryType);
    }

    [Fact]
    public void UnknownSummaryTypeIsAnError()
    {
        var report = Apply([], [Summary(SummaryRowId, "S", "fortnight")]);

        Assert.Contains(report.Errors, e => e.Contains("fortnight"));
        Assert.Empty(_db.LogSummaries);
    }

    [Fact]
    public void UntypedEntryDefaultsGeneral()
    {
        Apply(Entry(EntryRowId, "No type"), Entry("ea0213e26cdf4e1899971d83bef9f648", "Typed", type: "meeting"));

        Assert.Equal(LogContext.General, _db.SALogEntries.Single(e => e.Contents == "No type").ContextType);
        Assert.Equal(LogContext.Meeting, _db.SALogEntries.Single(e => e.Contents == "Typed").ContextType);
    }

    [Fact]
    public void StableIdFromRowId()
    {
        Apply(Entry(EntryRowId, "Guid id"), Entry("v1-row-7", "Text id"));

        Assert.Equal(Guid.Parse(EntryRowId), _db.SALogEntries.Single(e => e.Contents == "Guid id").Id);
        Assert.Equal(V1ProjectImporter.StableId("v1-row-7"), _db.SALogEntries.Single(e => e.Contents == "Text id").Id);
    }

    [Fact]
    public void NoParentCreated()
    {
        Apply([Entry(EntryRowId, "Dinner.", compressed: true)], [Summary(SummaryRowId, "Week.", "week", compressed: true)]);

        Assert.Null(_db.SALogEntries.Single().SummaryId);
        Assert.Null(_db.LogSummaries.Single().SummaryId);
        Assert.Single(_db.LogSummaries);
    }

    public void Dispose()
    {
        _db.Dispose();
        _directory.Dispose();
    }
}
