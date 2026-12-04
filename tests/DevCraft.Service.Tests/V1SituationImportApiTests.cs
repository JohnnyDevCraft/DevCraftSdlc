using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using DevCraft.Core.Domain;
using DevCraft.Core.Migration;
using Microsoft.Extensions.DependencyInjection;

namespace DevCraft.Service.Tests;

/// <summary><c>POST /api/situation/import-v1</c> through the shared mapper (R7.9 to R7.14, TASK-073, TASK-075).</summary>
[Collection("Service")]
public class V1SituationImportApiTests : IClassFixture<ServiceFactory>
{
    private readonly ServiceFactory _factory;

    public V1SituationImportApiTests(ServiceFactory factory)
    {
        _factory = factory;
        _factory.CreateClient().Dispose();
    }

    private string Profile => Path.Combine(_factory.Root, "profile", ".DevCraft");

    private string Situation => Path.Combine(Profile, "situation");

    /// <summary>Writes a file-mode Version 1 store whose row ids carry <paramref name="tag"/>, so tests sharing the database never collide.</summary>
    private void SeedFiles(string tag, string storage = "file")
    {
        Directory.CreateDirectory(Situation);
        File.WriteAllText(Path.Combine(Profile, "configure.json"), $$"""{ "SituationStorage": "{{storage}}" }""");
        File.WriteAllText(Path.Combine(Situation, "people.json"),
            $$"""[ { "RowId": "person-{{tag}}", "FirstName": "Grace", "LastName": "Hopper-{{tag}}", "Status": "ACTIVE" } ]""");
        File.WriteAllText(Path.Combine(Situation, "log-entries.json"), $$"""
            [ { "RowId": "entry-a-{{tag}}", "DateTime": "2026-10-11T17:47:34Z", "LogData": "Compressed {{tag}}", "IsCompressed": true },
              { "RowId": "entry-b-{{tag}}", "DateTime": "2026-10-12T09:00:00Z", "LogData": "Open {{tag}}", "IsCompressed": false },
              { "DateTime": "2026-10-13T09:00:00Z", "LogData": "No id {{tag}}", "IsCompressed": false } ]
            """);
        File.WriteAllText(Path.Combine(Situation, "summaries.json"), $$"""
            [ { "RowId": "sum-day-{{tag}}", "DateTime": "2026-10-11T00:00:00Z", "SummaryData": "Day {{tag}}", "Type": "day", "IsCompressed": false },
              { "RowId": "sum-sprint-{{tag}}", "DateTime": "2026-10-11T00:00:00Z", "SummaryData": "Sprint {{tag}}", "Type": "sprint", "IsCompressed": false },
              { "RowId": "sum-week-{{tag}}", "DateTime": "2026-10-11T00:00:00Z", "SummaryData": "Week {{tag}}", "Type": "week", "IsCompressed": true },
              { "RowId": "sum-year-{{tag}}", "DateTime": "2026-10-11T00:00:00Z", "SummaryData": "Year {{tag}}", "Type": "year", "IsCompressed": false } ]
            """);
    }

    private async Task<JsonObject> Import()
    {
        var response = await _factory.Authorized().PostAsync("/api/situation/import-v1", null);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonObject>())!;
    }

    private static string Tag() => Guid.NewGuid().ToString("N")[..8];

    [Fact]
    public async Task ReportHasAllCounters()
    {
        var tag = Tag();
        SeedFiles(tag);

        var body = await Import();

        Assert.Equal(1, body["peopleAdded"]!.GetValue<int>());
        Assert.Equal(3, body["logEntriesAdded"]!.GetValue<int>());
        Assert.Equal(4, body["summariesAdded"]!.GetValue<int>());
        Assert.Equal(0, body["skipped"]!.GetValue<int>());
        Assert.Equal(0, body["markedLegacy"]!.GetValue<int>());
        Assert.Equal(0, body["alreadyRolledUp"]!.GetValue<int>());
        Assert.Empty(body["alreadyRolledUpRecords"]!.AsArray());
        Assert.Equal(1, body["derivedIds"]!.GetValue<int>());
        Assert.Equal(2, body["orphanSummaries"]!.GetValue<int>()); // day and sprint on the weeks scale
        Assert.Equal(1, body["topLevelSummaries"]!.GetValue<int>());
        Assert.Empty(body["errors"]!.AsArray());
        Assert.Equal("weeks", body["scale"]!.GetValue<string>());
        Assert.True(_factory.WithDb(db => db.SALogEntries.Single(e => e.Contents == $"Compressed {tag}").LegacySummarized));
        Assert.True(_factory.WithDb(db => db.LogSummaries.Single(s => s.Contents == $"Week {tag}").LegacySummarized));
        Assert.False(_factory.WithDb(db => db.SALogEntries.Single(e => e.Contents == $"Open {tag}").LegacySummarized));
    }

    [Fact]
    public async Task ScaleComesFromAppConfig()
    {
        var environment = _factory.Services.GetRequiredService<ServiceEnvironment>();
        SeedFiles(Tag());
        environment.Config.Situation.Scale = "sprint";
        try
        {
            var body = await Import();

            Assert.Equal("sprint", body["scale"]!.GetValue<string>());
            Assert.Equal(1, body["orphanSummaries"]!.GetValue<int>()); // day only: the weekly is compressed
            Assert.Equal(1, body["topLevelSummaries"]!.GetValue<int>());
        }
        finally
        {
            environment.Config.Situation.Scale = "weeks";
        }
    }

    [Fact]
    public async Task RepeatIsIdempotent()
    {
        SeedFiles(Tag());
        await Import();
        var counts = _factory.WithDb(db => (db.People.Count(), db.SALogEntries.Count(), db.LogSummaries.Count()));

        var second = await Import();

        Assert.Equal(0, second["peopleAdded"]!.GetValue<int>() + second["logEntriesAdded"]!.GetValue<int>() + second["summariesAdded"]!.GetValue<int>());
        Assert.Equal(0, second["markedLegacy"]!.GetValue<int>());
        Assert.Equal(8, second["skipped"]!.GetValue<int>());
        Assert.Equal(counts, _factory.WithDb(db => (db.People.Count(), db.SALogEntries.Count(), db.LogSummaries.Count())));
    }

    [Fact]
    public async Task LegacyFilesUnchanged()
    {
        SeedFiles(Tag());
        var before = Hashes();

        await Import();
        await Import();

        Assert.Equal(before, Hashes());
    }

    [Fact]
    public async Task MongoProfileRefusedNamingMigrate()
    {
        var tag = Tag();
        SeedFiles(tag, storage: "database");

        var body = await Import();

        var error = Assert.Single(body["errors"]!.AsArray())!.GetValue<string>();
        Assert.Contains("devcraft migrate", error);
        Assert.Equal(0, body["peopleAdded"]!.GetValue<int>());
        Assert.False(_factory.WithDb(db => db.People.Any(p => p.LastName == $"Hopper-{tag}")));
    }

    [Fact]
    public async Task ReimportBackfillsBeta11Rows()
    {
        var tag = Tag();
        SeedFiles(tag);
        // As beta.11 left them: stable ids from RowId, no marker; a random id for the row with no RowId; one since rolled up.
        var rolledUpId = _factory.WithDb(db =>
        {
            var month = new LogSummary { SummaryType = SummaryType.Month, Contents = $"Month {tag}" };
            var weekly = new LogSummary { Id = V1ProjectImporter.StableId($"sum-week-{tag}"), SummaryType = SummaryType.Weekly, Contents = $"Week {tag}", Summary = month };
            db.LogSummaries.AddRange(month, weekly);
            db.SALogEntries.Add(new SALogEntry { Id = V1ProjectImporter.StableId($"entry-a-{tag}"), LogDate = new DateTime(2026, 10, 11, 17, 47, 34, DateTimeKind.Utc), Contents = $"Compressed {tag}" });
            db.SALogEntries.Add(new SALogEntry { Id = Guid.NewGuid(), LogDate = new DateTime(2026, 10, 13, 9, 0, 0, DateTimeKind.Utc), Contents = $"No id {tag}" });
            db.SaveChanges();
            return weekly.Id;
        });

        var body = await Import();

        Assert.Equal(1, body["markedLegacy"]!.GetValue<int>());
        Assert.Equal(1, body["alreadyRolledUp"]!.GetValue<int>());
        Assert.Contains(body["alreadyRolledUpRecords"]!.AsArray(), r => r!.GetValue<string>().Contains(rolledUpId.ToString()));
        Assert.Equal(1, body["logEntriesAdded"]!.GetValue<int>()); // only "Open"; the no-RowId row matched by content
        Assert.Equal(1, _factory.WithDb(db => db.SALogEntries.Count(e => e.Contents == $"No id {tag}")));
        Assert.True(_factory.WithDb(db => db.SALogEntries.Single(e => e.Contents == $"Compressed {tag}").LegacySummarized));
        var weekly = _factory.WithDb(db => db.LogSummaries.Single(s => s.Id == rolledUpId));
        Assert.NotNull(weekly.SummaryId);
        Assert.False(weekly.LegacySummarized);
    }

    private SortedDictionary<string, string> Hashes() =>
        new(Directory.EnumerateFiles(Situation).ToDictionary(f => Path.GetFileName(f), f => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(f)))));
}
