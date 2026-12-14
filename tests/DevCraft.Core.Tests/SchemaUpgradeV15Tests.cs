using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Storage;

namespace DevCraft.Core.Tests;

/// <summary>
/// Schema version 15 (WI-145 TEST-101): the project automatic merge switch, review verdicts, agent roles, the merge state
/// of each Feature and the validation commands. An upgrade turns nothing on (R1, R2).
/// </summary>
public class SchemaUpgradeV15Tests
{
    private static void SeedVersion14(TestDirectory directory)
    {
        using var context = directory.CreateContext();
        var (_, _, feature) = Seed.Feature(context, FeatureStatus.Approval);
        var system = new AgentSystem { Name = "Claude Code", Executable = "claude" };
        var model = new AgentSystemModel { Name = "opus", Value = "opus", AgentSystem = system };
        context.Agents.Add(new Agent { Name = "Coder", System = system, Model = model, Status = FeatureStatus.Implementation });
        context.AgentRuns.Add(new AgentRun { FeatureId = feature.Id, Kind = AgentRunKind.Review, Outcome = AgentRunOutcome.Completed });
        context.SaveChanges();
        SchemaShapes.ShapeAsVersion(context, 14);
    }

    [Fact]
    public void SqliteUpgradeFrom14KeepsRowsAndTurnsNothingOn()
    {
        using var directory = new TestDirectory();
        SeedVersion14(directory);

        using (var context = directory.CreateContext())
        {
            DatabaseInitializer.Initialize(context);
        }

        using (var context = directory.CreateContext())
        {
            Assert.Equal(DatabaseInitializer.CurrentSchemaVersion, context.SchemaInfo.Single().Version);
            Assert.False(context.Projects.Single().AutoMerge);
            Assert.Equal(AgentRole.Step, context.Agents.Single().Role);
            // A review finished before the upgrade has no verdict, so it never counts as an approval (R6).
            Assert.Null(context.AgentRuns.Single().ReviewVerdict);
            Assert.Empty(context.FeatureMergeStates.ToList());
            Assert.Empty(context.ValidationCommands.ToList());
        }
    }

    [Fact]
    public void UpgradedDatabaseHasTheShapeOfANewOne()
    {
        using var upgraded = new TestDirectory();
        SeedVersion14(upgraded);
        using var fresh = new TestDirectory();

        using var old = upgraded.CreateContext();
        DatabaseInitializer.Initialize(old);
        using var created = fresh.CreateContext();
        DatabaseInitializer.Initialize(created);

        Assert.Equal(SchemaShapes.Describe(created), SchemaShapes.Describe(old));
        foreach (var table in SchemaV15.Tables)
        {
            Assert.Equal(SchemaShapes.ColumnTypes(created, table), SchemaShapes.ColumnTypes(old, table));
        }
    }

    [Fact]
    public void RerunIsIdempotent()
    {
        using var directory = new TestDirectory();
        SeedVersion14(directory);
        using (var context = directory.CreateContext())
        {
            DatabaseInitializer.Initialize(context);
        }

        using (var context = directory.CreateContext())
        {
            SchemaUpgrader.Upgrade(context, 14);
            Assert.Equal(DatabaseInitializer.CurrentSchemaVersion, context.SchemaInfo.Single().Version);
        }
    }

    [Fact]
    public void AFeatureHasOneMergeStateAndTheRowsFollowTheirParents()
    {
        using var directory = new TestDirectory();
        using var context = directory.CreateContext();
        var (_, _, feature) = Seed.Feature(context, FeatureStatus.Approval);
        var run = new AgentRun { FeatureId = feature.Id, Kind = AgentRunKind.StepAgent };
        context.AgentRuns.Add(run);
        context.FeatureMergeStates.Add(new FeatureMergeState { FeatureId = feature.Id, HeadCommit = new string('a', 40) });
        context.ValidationCommands.Add(new ValidationCommand { RunId = run.Id, Kind = ValidationCommandKind.Build, Command = "dotnet build" });
        context.SaveChanges();

        context.ChangeTracker.Clear();
        context.FeatureMergeStates.Add(new FeatureMergeState { FeatureId = feature.Id });
        Assert.Throws<DbUpdateException>(() => context.SaveChanges());

        context.ChangeTracker.Clear();
        context.Features.Where(f => f.Id == feature.Id).ExecuteDelete();
        Assert.Empty(context.FeatureMergeStates.ToList());
        Assert.Empty(context.ValidationCommands.ToList());
    }

    [Theory]
    [InlineData("SqlServer")]
    [InlineData("MySql")]
    public void PlannedSqlAddsColumnsAndTablesForSqlServerAndMySql(string provider)
    {
        using var context = SchemaShapes.ProviderContext(provider);
        var model = context.GetService<IDesignTimeModel>().Model.GetRelationalModel();
        var sql = context.GetService<ISqlGenerationHelper>();

        var planned = SchemaUpgrader.PlannedSql(context, 14);

        foreach (var (table, name, _) in SchemaV15.Columns)
        {
            var column = model.FindTable(table, null)!.FindColumn(name)!;
            Assert.Contains(planned, c => c.Contains("ALTER TABLE " + sql.DelimitIdentifier(table), StringComparison.Ordinal)
                && c.Contains(sql.DelimitIdentifier(name) + " " + column.StoreType, StringComparison.Ordinal));
        }

        foreach (var table in SchemaV15.Tables)
        {
            Assert.Contains(planned, c => c.Contains("CREATE TABLE " + sql.DelimitIdentifier(table), StringComparison.Ordinal));
        }
    }

    [Fact]
    public void SqliteBackupTakenBeforeUpgrade()
    {
        using var directory = new TestDirectory();
        SeedVersion14(directory);

        using (var context = directory.CreateContext())
        {
            Assert.Equal(0, DatabaseStartup.Initialize(context, new StringWriter(), new RecordingServiceLog(), new FakeClock()));
        }

        var backup = Assert.Single(Directory.GetFiles(directory.Path, $"devcraft.db.pre-v{DatabaseInitializer.CurrentSchemaVersion}-*"));
        using var connection = new SqliteConnection($"Data Source={backup};Mode=ReadOnly;Pooling=False");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT \"Version\" FROM \"SchemaInfo\"";
        Assert.Equal(14L, command.ExecuteScalar());
    }
}
