using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Core.Tests;

public class SchemaUpgraderTests
{
    [Fact]
    public void Initialize_Version1Database_AddsInitPlanAndRecordsVersion2()
    {
        using var directory = new TestDirectory();
        using (var context = directory.CreateContext())
        {
            context.Database.ExecuteSqlRaw("ALTER TABLE \"WorkItems\" DROP COLUMN \"InitPlan\"");
            context.Database.ExecuteSqlRaw("DROP TABLE \"TrelloWatchers\"");
            DropVersion3Columns(context);
            context.SchemaInfo.Add(new SchemaInfo { Id = 1, Version = 1 });
            context.SaveChanges();
        }

        using (var context = directory.CreateContext())
        {
            DatabaseInitializer.Initialize(context);
            context.WorkItems.Add(new WorkItem { Name = "Planned", Number = 1, InitPlan = "{}" });
            context.SaveChanges();
        }

        using (var context = directory.CreateContext())
        {
            Assert.Equal(DatabaseInitializer.CurrentSchemaVersion, context.SchemaInfo.Single().Version);
            Assert.Equal("{}", context.WorkItems.Single().InitPlan);
        }
    }

    [Fact]
    public void Initialize_NewDatabase_StartsAtCurrentVersion()
    {
        using var directory = new TestDirectory();
        using var context = directory.CreateContext();

        DatabaseInitializer.Initialize(context);

        Assert.Equal(4, DatabaseInitializer.CurrentSchemaVersion);
        Assert.Equal(4, context.SchemaInfo.Single().Version);
    }

    [Fact]
    public void Initialize_Version2DatabaseThatAlreadyHasTheTable_StillUpgrades()
    {
        using var directory = new TestDirectory();
        using (var context = directory.CreateContext())
        {
            context.SchemaInfo.Add(new SchemaInfo { Id = 1, Version = 2 });
            context.SaveChanges();
        }

        using (var context = directory.CreateContext())
        {
            DatabaseInitializer.Initialize(context);
            Assert.Equal(DatabaseInitializer.CurrentSchemaVersion, context.SchemaInfo.Single().Version);
        }
    }

    [Fact]
    public void Initialize_Version2Database_AddsTrelloWatchersTable()
    {
        using var directory = new TestDirectory();
        using (var context = directory.CreateContext())
        {
            context.Database.ExecuteSqlRaw("DROP TABLE \"TrelloWatchers\"");
            DropVersion3Columns(context);
            context.SchemaInfo.Add(new SchemaInfo { Id = 1, Version = 2 });
            context.WorkItems.Add(new WorkItem { Name = "Kept", Number = 1 });
            context.SaveChanges();
        }

        using (var context = directory.CreateContext())
        {
            DatabaseInitializer.Initialize(context);
            context.AgentSystems.Add(new AgentSystem { Name = "Claude Code", Executable = "claude", InteractiveArguments = "--dangerously-skip-permissions" });
            context.TrelloWatchers.Add(new TrelloWatcher { BoardId = "B1", BoardName = "Board", IntakeListId = "L1", IntakeListName = "In", ImportedListId = "L2", ImportedListName = "Done" });
            context.SaveChanges();
        }

        using (var context = directory.CreateContext())
        {
            Assert.Equal(DatabaseInitializer.CurrentSchemaVersion, context.SchemaInfo.Single().Version);
            Assert.Equal("In", context.TrelloWatchers.Single().IntakeListName);
            Assert.Equal("Kept", context.WorkItems.Single().Name);
            Assert.Equal("--dangerously-skip-permissions", context.AgentSystems.Single().InteractiveArguments);
        }
    }

    [Fact]
    public void Initialize_Version3Database_AddsFeatureDocFileName()
    {
        using var directory = new TestDirectory();
        using (var context = directory.CreateContext())
        {
            context.Database.ExecuteSqlRaw("ALTER TABLE \"FeatureDocs\" DROP COLUMN \"FileName\"");
            context.SchemaInfo.Add(new SchemaInfo { Id = 1, Version = 3 });
            context.SaveChanges();
        }

        using (var context = directory.CreateContext())
        {
            DatabaseInitializer.Initialize(context);
            var (_, _, feature) = Seed.Feature(context, FeatureStatus.Discovery, AutomationLevel.None);
            context.FeatureDocs.Add(new FeatureDoc { FeatureId = feature.Id, Type = FileType.Attachment, FileName = "notes/a.md", Contents = "# A" });
            context.SaveChanges();
        }

        using (var context = directory.CreateContext())
        {
            Assert.Equal(4, context.SchemaInfo.Single().Version);
            Assert.Equal("notes/a.md", context.FeatureDocs.Single().FileName);
        }
    }

    private static void DropVersion3Columns(DevCraftDbContext context)
    {
        context.Database.ExecuteSqlRaw("ALTER TABLE \"FeatureDocs\" DROP COLUMN \"FileName\"");
        context.Database.ExecuteSqlRaw("ALTER TABLE \"AgentSystems\" DROP COLUMN \"InteractiveArguments\"");
        context.Database.ExecuteSqlRaw("ALTER TABLE \"AgentRuns\" DROP COLUMN \"Interactive\"");
    }

    [Fact]
    public void FileType_IncludesWorkItemDossier()
    {
        Assert.True(Enum.IsDefined(FileType.WorkItemDossier));
    }
}
