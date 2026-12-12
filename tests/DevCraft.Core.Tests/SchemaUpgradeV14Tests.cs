using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Storage;

namespace DevCraft.Core.Tests;

/// <summary>
/// Schema version 14 (WI-143): the Repo Group manual hold, the local merge record and reviewed commits on Features and
/// agent runs (R4.2, R11.1). Every new column defaults so existing rows read unchanged.
/// </summary>
public class SchemaUpgradeV14Tests
{
    private static Guid SeedGroupsAndHolder(DevCraftDbContext context)
    {
        var (project, _, feature) = Seed.Feature(context, FeatureStatus.Implementation);
        var first = new RepoGroup { Name = "first", Path = "/repos/first", SortOrder = 1 };
        var second = new RepoGroup { Name = "second", Path = "/repos/second", SortOrder = 2, ForPrs = true };
        var held = new Repo { Project = project, RepoGroup = first, FolderName = "api" };
        context.Repos.AddRange(held, new Repo { Project = project, RepoGroup = second, FolderName = "api" });
        context.SaveChanges();
        feature.RepoId = held.Id;
        feature.Branch = "feature/WI-1-x";
        context.SaveChanges();
        return feature.Id;
    }

    [Fact]
    public void SqliteUpgradeFrom13KeepsGroupsAndAssignments()
    {
        using var directory = new TestDirectory();
        Guid featureId;
        Guid? heldRepo;
        using (var context = directory.CreateContext())
        {
            featureId = SeedGroupsAndHolder(context);
            heldRepo = context.Features.Single().RepoId;
            SchemaShapes.ShapeAsVersion(context, 13);
        }

        using (var context = directory.CreateContext())
        {
            DatabaseInitializer.Initialize(context);
        }

        using (var context = directory.CreateContext())
        {
            Assert.Equal(DatabaseInitializer.CurrentSchemaVersion, context.SchemaInfo.Single().Version);
            Assert.Equal(["first", "second"], context.RepoGroups.OrderBy(g => g.SortOrder).Select(g => g.Name));
            Assert.All(context.RepoGroups.ToList(), g => Assert.False(g.IsLocked));
            var feature = context.Features.Single(f => f.Id == featureId);
            Assert.Equal(heldRepo, feature.RepoId);
            Assert.Equal("feature/WI-1-x", feature.Branch);
            Assert.Equal(LocalMergeStatus.None, feature.LocalMergeStatus);
            Assert.Null(feature.ReviewedCommit);
        }
    }

    [Fact]
    public void RerunIsIdempotent()
    {
        using var directory = new TestDirectory();
        using (var context = directory.CreateContext())
        {
            SeedGroupsAndHolder(context);
            SchemaShapes.ShapeAsVersion(context, 13);
        }

        using (var context = directory.CreateContext())
        {
            DatabaseInitializer.Initialize(context);
        }

        using (var context = directory.CreateContext())
        {
            SchemaUpgrader.Upgrade(context, 13);
        }

        using (var context = directory.CreateContext())
        {
            Assert.Equal(DatabaseInitializer.CurrentSchemaVersion, context.SchemaInfo.Single().Version);
            var shape = SchemaShapes.Describe(context);
            foreach (var (table, name, _) in SchemaV14.Columns)
            {
                Assert.Single(shape[table].Split(','), c => c == name);
            }
        }
    }

    [Theory]
    [InlineData("SqlServer")]
    [InlineData("MySql")]
    public void PlannedSqlAddsColumnsForSqlServerAndMySql(string provider)
    {
        using var context = SchemaShapes.ProviderContext(provider);
        var model = context.GetService<IDesignTimeModel>().Model.GetRelationalModel();
        var sql = context.GetService<ISqlGenerationHelper>();

        var planned = SchemaUpgrader.PlannedSql(context, 13);

        foreach (var (table, name, _) in SchemaV14.Columns)
        {
            var column = model.FindTable(table, null)!.FindColumn(name)!;
            Assert.Contains(planned, c => c.Contains("ALTER TABLE " + sql.DelimitIdentifier(table), StringComparison.Ordinal)
                && c.Contains(sql.DelimitIdentifier(name) + " " + column.StoreType, StringComparison.Ordinal));
        }
    }

    [Fact]
    public void SqliteBackupTakenBeforeUpgrade()
    {
        using var directory = new TestDirectory();
        using (var context = directory.CreateContext())
        {
            SeedGroupsAndHolder(context);
            SchemaShapes.ShapeAsVersion(context, 13);
        }

        using (var context = directory.CreateContext())
        {
            Assert.Equal(0, DatabaseStartup.Initialize(context, new StringWriter(), new RecordingServiceLog(), new FakeClock()));
        }

        var backup = Assert.Single(Directory.GetFiles(directory.Path, $"devcraft.db.pre-v{DatabaseInitializer.CurrentSchemaVersion}-*"));
        using var connection = new SqliteConnection($"Data Source={backup};Mode=ReadOnly;Pooling=False");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT \"Version\" FROM \"SchemaInfo\"";
        Assert.Equal(13L, command.ExecuteScalar());
    }
}
