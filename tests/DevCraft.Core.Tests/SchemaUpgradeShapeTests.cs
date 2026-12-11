using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Storage;

namespace DevCraft.Core.Tests;

/// <summary>
/// Upgrades of databases shaped exactly like older schema versions: the columns and tables of later versions are
/// physically absent, as in a real install. Databases created at the current schema and only labelled as older hide
/// bugs where an upgrade step reads a column that does not exist yet (2.0.0-beta.10 crash loop).
/// </summary>
public class SchemaUpgradeShapeTests
{
    [Fact]
    public void ShapeAsVersion_1_ThenInitialize_MatchesFreshSchema()
    {
        using var fresh = new TestDirectory();
        using var upgraded = new TestDirectory();
        using (var context = upgraded.CreateContext())
        {
            SchemaShapes.ShapeAsVersion(context, 1);
        }

        using (var context = upgraded.CreateContext())
        {
            DatabaseInitializer.Initialize(context);
        }

        using var freshContext = fresh.CreateContext();
        using var upgradedContext = upgraded.CreateContext();
        Assert.Equal(SchemaShapes.Describe(freshContext), SchemaShapes.Describe(upgradedContext));
    }

    [Fact]
    public void UpgradeFromRealVersion4_WithInitPlan_ReachesCurrentAndMovesPlanProjects()
    {
        using var directory = new TestDirectory();
        Guid itemId, api, web;
        using (var context = directory.CreateContext())
        {
            (itemId, api, web) = SeedPlannedWorkItem(context);
            SchemaShapes.ShapeAsVersion(context, 4);
        }

        using (var context = directory.CreateContext())
        {
            DatabaseInitializer.Initialize(context);
        }

        using (var context = directory.CreateContext())
        {
            Assert.Equal(DatabaseInitializer.CurrentSchemaVersion, context.SchemaInfo.Single().Version);
            var links = context.WorkItemProjects.Where(p => p.WorkItemId == itemId).ToList();
            Assert.Equal(2, links.Count);
            var apiLink = links.Single(l => l.ProjectId == api);
            Assert.True(apiLink.Writes);
            Assert.Equal(ProjectLinkSource.Agent, apiLink.AddedBy);
            Assert.Equal(ProjectLinkSource.Operator, links.Single(l => l.ProjectId == web).AddedBy);
            var plan = context.WorkItems.Single(w => w.Id == itemId).InitPlan!;
            Assert.DoesNotContain("\"projects\"", plan);
            Assert.Contains("Login API", plan);
        }
    }

    [Fact]
    public void UpgradeFromRealVersion4_WithoutInitPlan_ReachesCurrent()
    {
        using var directory = new TestDirectory();
        using (var context = directory.CreateContext())
        {
            Seed.Feature(context);
            SchemaShapes.ShapeAsVersion(context, 4);
        }

        using (var context = directory.CreateContext())
        {
            DatabaseInitializer.Initialize(context);
        }

        using (var context = directory.CreateContext())
        {
            Assert.Equal(DatabaseInitializer.CurrentSchemaVersion, context.SchemaInfo.Single().Version);
            Assert.Single(context.Features);
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    [InlineData(9)]
    public void UpgradeFromRealVersion_ReachesCurrent(int version)
    {
        using var directory = new TestDirectory();
        using (var context = directory.CreateContext())
        {
            Seed.Feature(context);
            SchemaShapes.ShapeAsVersion(context, version);
        }

        using (var context = directory.CreateContext())
        {
            DatabaseInitializer.Initialize(context);
        }

        using (var context = directory.CreateContext())
        {
            Assert.Equal(DatabaseInitializer.CurrentSchemaVersion, context.SchemaInfo.Single().Version);
            Assert.Equal("F", context.Features.Single().Name);
        }
    }

    [Fact]
    public void UpgradeFromBeta10PartialState_ReachesCurrent()
    {
        // The state the beta.10 crash loop left behind: version 5 columns added, version still 4.
        using var directory = new TestDirectory();
        Guid itemId;
        using (var context = directory.CreateContext())
        {
            (itemId, _, _) = SeedPlannedWorkItem(context);
            SchemaShapes.ShapeAsVersion(context, 5, recordedVersion: 4);
        }

        using (var context = directory.CreateContext())
        {
            DatabaseInitializer.Initialize(context);
        }

        using (var context = directory.CreateContext())
        {
            Assert.Equal(DatabaseInitializer.CurrentSchemaVersion, context.SchemaInfo.Single().Version);
            Assert.Equal(2, context.WorkItemProjects.Count(p => p.WorkItemId == itemId));
        }
    }

    [Fact]
    public void Upgrade_DataStepFails_RollsBackAllDataStepsAndKeepsVersion()
    {
        using var directory = new TestDirectory();
        Guid featureId, itemId;
        using (var context = directory.CreateContext())
        {
            featureId = SeedIdleFeatureHoldingCopy(context);
            (itemId, _, _) = SeedPlannedWorkItem(context);
            SchemaShapes.ShapeAsVersion(context, 4);
            ForceWorkItemProjectInsertsToFail(context);
        }

        using (var context = directory.CreateContext())
        {
            var failure = Assert.Throws<SchemaUpgradeException>(() => DatabaseInitializer.Initialize(context));
            Assert.Equal(4, failure.FromVersion);
            Assert.Equal(DatabaseInitializer.CurrentSchemaVersion, failure.TargetVersion);
            Assert.Equal("data for version 5", failure.Step);
            Assert.StartsWith($"Database upgrade from schema version 4 to {DatabaseInitializer.CurrentSchemaVersion} failed at data for version 5:", failure.Message);
        }

        using (var context = directory.CreateContext())
        {
            // ReleaseIdleCopies ran and saved before MovePlanProjects failed; the transaction must undo it.
            Assert.NotNull(context.Features.Single(f => f.Id == featureId).RepoId);
            Assert.Equal(4, context.SchemaInfo.Select(s => s.Version).Single());
            Assert.Contains("\"projects\"", context.WorkItems.Where(w => w.Id == itemId).Select(w => w.InitPlan).Single());
        }
    }

    [Fact]
    public void Upgrade_AfterFailedDataStep_RetrySucceeds()
    {
        using var directory = new TestDirectory();
        Guid featureId, itemId;
        using (var context = directory.CreateContext())
        {
            featureId = SeedIdleFeatureHoldingCopy(context);
            (itemId, _, _) = SeedPlannedWorkItem(context);
            SchemaShapes.ShapeAsVersion(context, 4);
            ForceWorkItemProjectInsertsToFail(context);
        }

        using (var context = directory.CreateContext())
        {
            Assert.ThrowsAny<Exception>(() => DatabaseInitializer.Initialize(context));
        }

        using (var context = directory.CreateContext())
        {
            context.Database.ExecuteSqlRaw("DROP TRIGGER \"ForceFailure\"");
            DatabaseInitializer.Initialize(context);
        }

        using (var context = directory.CreateContext())
        {
            Assert.Equal(DatabaseInitializer.CurrentSchemaVersion, context.SchemaInfo.Single().Version);
            Assert.Null(context.Features.Single(f => f.Id == featureId).RepoId);
            var links = context.WorkItemProjects.Where(p => p.WorkItemId == itemId).ToList();
            Assert.Equal(2, links.Count);
            Assert.Single(links, l => l.AddedBy == ProjectLinkSource.Agent);
        }
    }

    [Fact]
    public void Upgrade_ColumnStepFails_ThrowsSchemaUpgradeExceptionNamingStep()
    {
        using var directory = new TestDirectory();
        using (var context = directory.CreateContext())
        {
            SchemaShapes.ShapeAsVersion(context, 4);
            context.Database.ExecuteSqlRaw("DROP TABLE \"WorkItemProjects\"");
        }

        using (var context = directory.CreateContext())
        {
            var failure = Assert.Throws<SchemaUpgradeException>(() => DatabaseInitializer.Initialize(context));
            Assert.Equal(4, failure.FromVersion);
            Assert.Equal("columns for version 5", failure.Step);
        }
    }

    [Theory]
    [InlineData("SqlServer")]
    [InlineData("MySql")]
    public void Version11_PlannedSql_MatchesModelPerProvider(string provider)
    {
        using var context = SchemaShapes.ProviderContext(provider);
        var model = context.GetService<IDesignTimeModel>().Model.GetRelationalModel();
        var sql = context.GetService<ISqlGenerationHelper>();

        var planned = SchemaUpgrader.PlannedSql(context, 10);

        foreach (var name in new[] { "ManagerSyncSettings", "ManagerSyncStates", "ManagerSyncRecords", "ManagerDirectiveJournal" })
        {
            var table = model.FindTable(name, null);
            Assert.NotNull(table);
            var create = Assert.Single(planned, c => c.Contains("CREATE TABLE " + sql.DelimitIdentifier(name), StringComparison.Ordinal));
            foreach (var column in table.Columns)
            {
                var nullability = column.IsNullable ? " NULL" : " NOT NULL";
                Assert.Contains(sql.DelimitIdentifier(column.Name) + " " + column.StoreType + nullability, create, StringComparison.Ordinal);
            }

            foreach (var index in table.Indexes.Where(i => i.IsUnique))
            {
                Assert.Single(planned, c => c.Contains("CREATE UNIQUE INDEX " + sql.DelimitIdentifier(index.Name), StringComparison.Ordinal));
            }
        }

        Assert.Single(model.FindTable("ManagerSyncRecords", null)!.Indexes, i => i.IsUnique
            && i.Columns.Select(c => c.Name).SequenceEqual(["EntityType", "SourceId"]));
        Assert.Single(model.FindTable("ManagerDirectiveJournal", null)!.Indexes, i => i.IsUnique
            && i.Columns.Select(c => c.Name).SequenceEqual(["Origin", "DirectiveId"]));

        var origin = model.FindTable("FeatureLogs", null)!.FindColumn("Origin")!;
        Assert.True(origin.IsNullable);
        Assert.Contains(planned, c => c.Contains("ALTER TABLE " + sql.DelimitIdentifier("FeatureLogs"), StringComparison.Ordinal)
            && c.EndsWith(sql.DelimitIdentifier("Origin") + " " + origin.StoreType + " NULL", StringComparison.Ordinal));
    }

    /// <summary>An open Feature nobody works on, still holding a working copy: version 5's data step releases it.</summary>
    private static Guid SeedIdleFeatureHoldingCopy(DevCraftDbContext context)
    {
        var (project, _, feature) = Seed.Feature(context, FeatureStatus.Implementation, AutomationLevel.None);
        var repo = new Repo { Project = project, RepoGroup = new RepoGroup { Name = "repos", Path = "/repos" }, FolderName = "p" };
        context.Repos.Add(repo);
        feature.Repo = repo;
        context.SaveChanges();
        return feature.Id;
    }

    /// <summary>Makes MovePlanProjects fail after ReleaseIdleCopies has already saved.</summary>
    private static void ForceWorkItemProjectInsertsToFail(DevCraftDbContext context) =>
        context.Database.ExecuteSqlRaw(
            "CREATE TRIGGER \"ForceFailure\" BEFORE INSERT ON \"WorkItemProjects\" BEGIN SELECT RAISE(ABORT, 'forced failure'); END");

    /// <summary>A waiting Work Init plan naming two Projects, one of them already linked by the operator.</summary>
    private static (Guid ItemId, Guid Api, Guid Web) SeedPlannedWorkItem(DevCraftDbContext context)
    {
        var apiProject = new Project { Name = "Api", RemoteRepoUrl = "https://example.test/api" };
        var webProject = new Project { Name = "Web", RemoteRepoUrl = "https://example.test/web" };
        context.Projects.AddRange(apiProject, webProject);
        context.SaveChanges();
        var number = (context.WorkItems.Select(w => (int?)w.Number).Max() ?? 0) + 1;
        var item = new WorkItem { Name = "Waiting", Number = number, Status = WorkItemStatus.Ready };
        item.Projects.Add(new WorkItemProject { ProjectId = webProject.Id, Writes = false });
        item.InitPlan = "{\"projects\":[{\"projectId\":\"" + apiProject.Id + "\",\"writes\":true},{\"projectId\":\"" + webProject.Id + "\",\"writes\":false}],"
                        + "\"features\":[{\"projectId\":\"" + apiProject.Id + "\",\"name\":\"Login API\",\"description\":null,\"spec\":null}]}";
        context.WorkItems.Add(item);
        context.SaveChanges();
        return (item.Id, apiProject.Id, webProject.Id);
    }
}
