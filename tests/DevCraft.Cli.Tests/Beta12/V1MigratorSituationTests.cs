using DevCraft.Cli;
using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Cli.Tests.Beta12;

/// <summary>The MongoDB path of <c>devcraft migrate</c> goes through the shared Version 1 mapper (R7.15, TASK-074).</summary>
public sealed class V1MigratorSituationTests : IDisposable
{
    private static readonly DateTimeOffset Day = new(2026, 10, 11, 9, 0, 0, TimeSpan.Zero);
    private readonly TestDirectory _root = new();

    public V1MigratorSituationTests()
    {
        Directory.CreateDirectory(Profile);
        Directory.CreateDirectory(DataFolder);
        File.WriteAllText(Path.Combine(Profile, "configure.json"), """
            {
              "Skills": [], "Standards": [], "Architectures": [], "Templates": [], "ProjectTypes": [], "FeatureStorageTypes": [],
              "SupportedClients": [], "SituationEnabled": true, "SituationScale": "weeks", "SituationStorage": "database",
              "SituationConnection": "mongodb://example.invalid:27017", "SchemaVersion": 1
            }
            """);
        File.WriteAllText(AppConfigPath, System.Text.Json.JsonSerializer.Serialize(new { DataFolder }));
    }

    private string Profile => Path.Combine(_root.Path, "profile");

    private string DataFolder => Path.Combine(_root.Path, "data");

    private string AppConfigPath => Path.Combine(_root.Path, "AppConfig.json");

    private FakeSituationStore Store { get; } = new(new SituationSnapshot(
        [new SituationPerson("p1", "Ada", "Lovelace", "ada@example.test", "1", "Peer", "ACTIVE")],
        [
            new SituationLogEntry("l1", Day, "Old, compressed", IsCompressed: true),
            new SituationLogEntry("l2", Day.AddDays(1), "Still open", IsCompressed: false),
        ],
        [
            new SituationSummary("s1", Day, "Weekly, compressed", "weekly", IsCompressed: true),
            new SituationSummary("s2", Day, "A daily", "day", IsCompressed: false),
            new SituationSummary("s3", Day, "The year", "year", IsCompressed: false),
        ]));

    private DevCraftDbContext Db()
    {
        var options = new DbContextOptionsBuilder<DevCraftDbContext>()
            .UseSqlite($"Data Source={Path.Combine(DataFolder, "devcraft.db")};Pooling=False")
            .Options;
        var db = new DevCraftDbContext(options);
        DatabaseInitializer.Initialize(db);
        return db;
    }

    [Fact]
    public void MongoRowsGoThroughSharedMapper()
    {
        V1MigrationReport report;
        using (var db = Db())
        {
            report = new V1Migrator(Profile, AppConfigPath, db, (_, _) => Store).Migrate();
        }

        Assert.False(Store.UncompressedOnly);
        Assert.NotNull(report.Situation);
        Assert.Equal(1, report.PeopleMigrated);
        Assert.Equal(2, report.LogEntriesMigrated);
        Assert.Equal(3, report.SummariesMigrated);
        Assert.Equal(1, report.Situation!.OrphanSummaries);
        Assert.Equal(1, report.Situation.TopLevelSummaries);
        using var check = Db();
        Assert.True(check.SALogEntries.Single(e => e.Contents == "Old, compressed").LegacySummarized);
        Assert.False(check.SALogEntries.Single(e => e.Contents == "Still open").LegacySummarized);
        var weekly = check.LogSummaries.Single(s => s.Contents == "Weekly, compressed");
        Assert.Equal(SummaryType.Weekly, weekly.SummaryType); // "weekly" was unmapped on the old MongoDB path
        Assert.True(weekly.LegacySummarized);
        Assert.Null(weekly.SummaryId);

        using (var db = Db())
        {
            var second = new V1Migrator(Profile, AppConfigPath, db, (_, _) => Store).Migrate();
            Assert.Equal(0, second.PeopleMigrated + second.LogEntriesMigrated + second.SummariesMigrated);
            Assert.Equal(6, second.Situation!.Skipped);
        }
    }

    [Fact]
    public void ReportPrinted()
    {
        var output = new StringWriter();

        var code = V2Commands.Migrate(Profile, output, AppConfigPath, (_, _) => Store);

        Assert.Equal(0, code);
        var text = output.ToString();
        Assert.Contains("People added: 1", text);
        Assert.Contains("Log entries added: 2", text);
        Assert.Contains("Summaries added: 3", text);
        Assert.Contains("Marked legacy (summarized in Version 1): 0", text);
        Assert.Contains("Already rolled up (link kept): 0", text);
        Assert.Contains("Derived ids (no Version 1 RowId): 0", text);
        Assert.Contains("Summaries no level of the weeks scale rolls up: 1", text);
        Assert.Contains("Top level (terminal) summaries: 1", text);
        Assert.DoesNotContain("mongodb://", text);
    }

    public void Dispose() => _root.Dispose();
}
