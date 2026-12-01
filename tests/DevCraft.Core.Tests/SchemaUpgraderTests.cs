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
            Assert.Equal(2, context.SchemaInfo.Single().Version);
            Assert.Equal("{}", context.WorkItems.Single().InitPlan);
        }
    }

    [Fact]
    public void Initialize_NewDatabase_StartsAtCurrentVersion()
    {
        using var directory = new TestDirectory();
        using var context = directory.CreateContext();

        DatabaseInitializer.Initialize(context);

        Assert.Equal(2, DatabaseInitializer.CurrentSchemaVersion);
        Assert.Equal(2, context.SchemaInfo.Single().Version);
    }

    [Fact]
    public void FileType_IncludesWorkItemDossier()
    {
        Assert.True(Enum.IsDefined(FileType.WorkItemDossier));
    }
}
