using DevCraft.Core.Automation;
using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Storage;

namespace DevCraft.Core.Tests;

/// <summary>
/// Schema version 13 (WI-132): log sequence, length, iteration and resolution columns, run iteration and manifest
/// fields, the RunResources table, a backfill data step and a post-data index phase (R3.2, R3.9, R4.5, R6.3, AC12).
/// </summary>
public class SchemaUpgradeV13Tests
{
    private static readonly DateTime T0 = new(2026, 6, 1, 9, 0, 0, DateTimeKind.Utc);

    private static FeatureLog Log(Feature feature, LogType type, FeatureStatus status, string content, DateTime? date, Guid? id = null, string? origin = null) =>
        new() { Id = id ?? Guid.NewGuid(), FeatureId = feature.Id, Type = type, Status = status, Content = content, LogDate = date, Origin = origin };

    private static void Upgrade(TestDirectory directory)
    {
        using var context = directory.CreateContext();
        DatabaseInitializer.Initialize(context);
    }

    private static bool IndexExists(DevCraftDbContext context, string name) =>
        context.Database.SqlQueryRaw<int>("SELECT COUNT(*) AS \"Value\" FROM sqlite_master WHERE type = 'index' AND name = {0}", name).Single() == 1;

    [Fact]
    public void UpgradeAddsColumnsTableAndIndexes_Sqlite()
    {
        using var directory = new TestDirectory();
        using (var context = directory.CreateContext())
        {
            Seed.Feature(context);
            SchemaShapes.ShapeAsVersion(context, 12);
            Assert.False(IndexExists(context, SchemaV13.Indexes[0].Name));
        }

        Upgrade(directory);

        using (var context = directory.CreateContext())
        {
            Assert.Equal(DatabaseInitializer.CurrentSchemaVersion, context.SchemaInfo.Single().Version);
            var shape = SchemaShapes.Describe(context);
            foreach (var (table, name, _) in SchemaV13.Columns)
            {
                Assert.Contains(name, shape[table].Split(','));
            }

            Assert.True(shape.ContainsKey(SchemaV13.RunResourcesTable));
            Assert.All(SchemaV13.Indexes, index => Assert.True(IndexExists(context, index.Name), index.Name));
        }
    }

    [Fact]
    public void NewDatabase_IsSchema13()
    {
        using var directory = new TestDirectory();
        using var context = directory.CreateContext();

        DatabaseInitializer.Initialize(context);

        Assert.Equal(DatabaseInitializer.CurrentSchemaVersion, context.SchemaInfo.Single().Version);
        Assert.All(SchemaV13.Indexes, index => Assert.True(IndexExists(context, index.Name), index.Name));
    }

    [Fact]
    public void UpgradeTwiceIsIdempotent_AndExistingValuesAreUnchanged()
    {
        using var directory = new TestDirectory();
        IReadOnlyDictionary<string, string> shape12;
        SortedDictionary<string, string[]> before;
        using (var context = directory.CreateContext())
        {
            SchemaUpgradeSeed.Representative(context);
            SchemaShapes.ShapeAsVersion(context, 12);
            shape12 = SchemaShapes.Describe(context);
            before = SchemaUpgradeSeed.Snapshot(context, shape12);
        }

        Upgrade(directory);
        SortedDictionary<string, string[]> afterFirst, afterNew;
        using (var context = directory.CreateContext())
        {
            afterFirst = SchemaUpgradeSeed.Snapshot(context, shape12);
            afterNew = SchemaUpgradeSeed.Snapshot(context, SchemaShapes.Describe(context));
            SchemaUpgrader.Upgrade(context, 12);
        }

        using (var context = directory.CreateContext())
        {
            AssertSame(before, afterFirst);
            AssertSame(afterNew, SchemaUpgradeSeed.Snapshot(context, SchemaShapes.Describe(context)));
            Assert.Equal(DatabaseInitializer.CurrentSchemaVersion, context.SchemaInfo.Single().Version);
        }
    }

    private static void AssertSame(SortedDictionary<string, string[]> expected, SortedDictionary<string, string[]> actual)
    {
        Assert.Equal(expected.Keys, actual.Keys);
        foreach (var (table, rows) in expected.Where(t => t.Key != "SchemaInfo")) // the version row changes by design
        {
            Assert.True(rows.SequenceEqual(actual[table]), $"{table}:\n{string.Join("\n", rows)}\n---\n{string.Join("\n", actual[table])}");
        }
    }

    [Fact]
    public void SequenceBackfillOrdersNullDatesFirstThenId()
    {
        using var directory = new TestDirectory();
        Guid featureId;
        var a = new Guid("00000000-0000-0000-0000-00000000000a");
        var b = new Guid("00000000-0000-0000-0000-00000000000b");
        var c = new Guid("00000000-0000-0000-0000-00000000000c");
        var d = new Guid("00000000-0000-0000-0000-00000000000d");
        using (var context = directory.CreateContext())
        {
            var (_, _, feature) = Seed.Feature(context);
            featureId = feature.Id;
            context.FeatureLogs.AddRange(
                Log(feature, LogType.Comment, FeatureStatus.Discovery, "dated late", T0.AddHours(2), d),
                Log(feature, LogType.Comment, FeatureStatus.Discovery, "undated b", null, b),
                Log(feature, LogType.Comment, FeatureStatus.Discovery, "dated early", T0, c),
                Log(feature, LogType.Comment, FeatureStatus.Discovery, "undated a", null, a));
            context.SaveChanges();
            var (_, _, other) = Seed.Feature(context);
            context.FeatureLogs.Add(Log(other, LogType.Comment, FeatureStatus.Discovery, "other", T0));
            context.SaveChanges();
            SchemaShapes.ShapeAsVersion(context, 12);
        }

        Upgrade(directory);

        using (var context = directory.CreateContext())
        {
            var order = context.FeatureLogs.Where(l => l.FeatureId == featureId).OrderBy(l => l.Sequence).Select(l => new { l.Id, l.Sequence }).ToList();
            Assert.Equal([a, b, c, d], order.Select(o => o.Id));
            Assert.Equal([1L, 2L, 3L, 4L], order.Select(o => o.Sequence));
            Assert.Equal(1L, context.FeatureLogs.Single(l => l.FeatureId != featureId).Sequence);
        }
    }

    [Fact]
    public void ContentLengthBackfilledFromServedText()
    {
        using var directory = new TestDirectory();
        Guid plainId, remoteId;
        const string remote = "Fix <<<this>>> now\u200B";
        using (var context = directory.CreateContext())
        {
            var (_, _, feature) = Seed.Feature(context);
            var plain = Log(feature, LogType.Comment, FeatureStatus.Discovery, "héllo 😀", T0);
            var manager = Log(feature, LogType.Comment, FeatureStatus.Discovery, remote, T0.AddMinutes(1), origin: "Manager");
            context.FeatureLogs.AddRange(plain, manager);
            context.SaveChanges();
            (plainId, remoteId) = (plain.Id, manager.Id);
            SchemaShapes.ShapeAsVersion(context, 12);
        }

        Upgrade(directory);

        using (var context = directory.CreateContext())
        {
            Assert.Equal("héllo 😀".Length, context.FeatureLogs.Single(l => l.Id == plainId).ContentLength);
            Assert.Equal(RemoteInstructionText.Neutralize(remote)!.Length, context.FeatureLogs.Single(l => l.Id == remoteId).ContentLength);
            Assert.NotEqual(remote.Length, RemoteInstructionText.Neutralize(remote)!.Length);
        }
    }

    [Fact]
    public void FeatureIterationBackfilledOnlyWhenProven()
    {
        using var directory = new TestDirectory();
        Guid provenId, undatedId;
        using (var context = directory.CreateContext())
        {
            var (_, _, proven) = Seed.Feature(context, FeatureStatus.Approval);
            var t = T0;
            DateTime Next() => t = t.AddMinutes(1);
            context.FeatureLogs.AddRange(
                Log(proven, LogType.Complete, FeatureStatus.Analysis, "analysis done", Next()),
                Log(proven, LogType.Complete, FeatureStatus.Implementation, "Pull request: x", Next()),
                Log(proven, LogType.Comment, FeatureStatus.Approval, "return 1", Next()),
                Log(proven, LogType.Comment, FeatureStatus.Implementation, "work", Next()),
                Log(proven, LogType.Complete, FeatureStatus.Implementation, "Pull request: x", Next()),
                Log(proven, LogType.Comment, FeatureStatus.Approval, "return 2", Next()),
                Log(proven, LogType.Start, FeatureStatus.Implementation, "started", Next()),
                Log(proven, LogType.Complete, FeatureStatus.Implementation, "Pull request: x", Next()));
            var (_, _, undated) = Seed.Feature(context, FeatureStatus.Approval);
            context.FeatureLogs.AddRange(
                Log(undated, LogType.Complete, FeatureStatus.Analysis, "analysis done", null),
                Log(undated, LogType.Complete, FeatureStatus.Implementation, "Pull request: x", T0));
            context.SaveChanges();
            (provenId, undatedId) = (proven.Id, undated.Id);
            SchemaShapes.ShapeAsVersion(context, 12);
        }

        Upgrade(directory);

        using (var context = directory.CreateContext())
        {
            Assert.Equal(3, context.Features.Single(f => f.Id == provenId).Iteration);
            Assert.Null(context.Features.Single(f => f.Id == undatedId).Iteration);
            var iterations = context.FeatureLogs.Where(l => l.FeatureId == provenId).OrderBy(l => l.Sequence).Select(l => l.Iteration).ToList();
            Assert.Equal(new int?[] { null, 1, 2, 2, 2, 3, 3, 3 }, iterations);
            Assert.All(context.FeatureLogs.Where(l => l.FeatureId == undatedId).Select(l => l.Iteration).ToList(), Assert.Null);
        }
    }

    [Fact]
    public void ResumeAfterFailedDataStepCompletes()
    {
        using var directory = new TestDirectory();
        using (var context = directory.CreateContext())
        {
            var (_, _, feature) = Seed.Feature(context);
            context.FeatureLogs.Add(Log(feature, LogType.Comment, FeatureStatus.Discovery, "x", T0));
            context.SaveChanges();
            SchemaShapes.ShapeAsVersion(context, 12);
            context.Database.ExecuteSqlRaw("CREATE TRIGGER \"ForceFailure\" BEFORE UPDATE ON \"FeatureLogs\" BEGIN SELECT RAISE(ABORT, 'forced'); END");
        }

        using (var context = directory.CreateContext())
        {
            var failure = Assert.Throws<SchemaUpgradeException>(() => DatabaseInitializer.Initialize(context));
            Assert.Equal("data for version 13", failure.Step);
        }

        using (var context = directory.CreateContext())
        {
            Assert.Equal(12, context.SchemaInfo.Single().Version);
            context.Database.ExecuteSqlRaw("DROP TRIGGER \"ForceFailure\"");
            DatabaseInitializer.Initialize(context);
        }

        using (var context = directory.CreateContext())
        {
            Assert.Equal(DatabaseInitializer.CurrentSchemaVersion, context.SchemaInfo.Single().Version);
            Assert.Equal(1L, context.FeatureLogs.Single().Sequence);
        }
    }

    [Theory]
    [InlineData("SqlServer")]
    [InlineData("MySql")]
    public void PlannedSqlMatchesModel_SqlServerAndMySql(string provider)
    {
        using var context = SchemaShapes.ProviderContext(provider);
        var model = context.GetService<IDesignTimeModel>().Model.GetRelationalModel();
        var sql = context.GetService<ISqlGenerationHelper>();

        var planned = SchemaUpgrader.PlannedSql(context, 12);

        foreach (var (table, name, _) in SchemaV13.Columns)
        {
            var column = model.FindTable(table, null)!.FindColumn(name)!;
            Assert.Contains(planned, c => c.Contains("ALTER TABLE " + sql.DelimitIdentifier(table), StringComparison.Ordinal)
                && c.Contains(sql.DelimitIdentifier(name) + " " + column.StoreType, StringComparison.Ordinal));
        }

        Assert.Contains(planned, c => c.Contains("CREATE TABLE " + sql.DelimitIdentifier(SchemaV13.RunResourcesTable), StringComparison.Ordinal));
        foreach (var (name, table) in SchemaV13.Indexes)
        {
            Assert.Contains(planned, c => c.Contains(sql.DelimitIdentifier(name), StringComparison.Ordinal) && c.Contains("INDEX", StringComparison.Ordinal));
            Assert.NotNull(model.FindTable(table, null)!.Indexes.SingleOrDefault(i => i.Name == name));
        }
    }
}
