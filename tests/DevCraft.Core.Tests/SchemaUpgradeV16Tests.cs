using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using DevCraft.Core.Domain.ManagerSync;
using DevCraft.Core.ManagerSync;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Storage;

namespace DevCraft.Core.Tests;

/// <summary>
/// Schema version 16 (WI-151 TEST-040 to TEST-043): the local-only switch, typed holds, exclusion, the cycle outcome and the
/// removed-link memory. An upgrade sends nothing new and classifies the holds that already exist.
/// </summary>
public class SchemaUpgradeV16Tests
{
    private static void SeedVersion15(TestDirectory directory)
    {
        using var context = directory.CreateContext();
        var (project, _, _) = Seed.Feature(context, FeatureStatus.Approval);
        context.ManagerSyncStates.Add(new ManagerSyncState());
        Hold(context, ManagerSyncValidator.RemoteUrlRequired);
        Hold(context, "Manager rejected this feature \"x\": The name field is required.");
        Hold(context, "Manager refused this feature as too large (HTTP 413)");
        Hold(context, ManagerSyncHoldReasons.ServerError);
        context.ManagerSyncRecords.Add(new ManagerSyncRecord { EntityType = ManagerSyncEntityType.Repos, SourceId = Guid.NewGuid(), Revision = 1, AcknowledgedRevision = 1 });
        context.SaveChanges();
        SchemaShapes.ShapeAsVersion(context, 15);
        Assert.NotEqual(Guid.Empty, project.Id);
    }

    private static void Hold(DevCraftDbContext context, string reason) =>
        context.ManagerSyncRecords.Add(new ManagerSyncRecord { EntityType = ManagerSyncEntityType.Features, SourceId = Guid.NewGuid(), Revision = 1, HeldReason = reason });

    [Fact]
    public void V15DatabaseUpgradesToV16WithDefaults()
    {
        using var directory = new TestDirectory();
        SeedVersion15(directory);

        using (var context = directory.CreateContext())
        {
            DatabaseInitializer.Initialize(context);
        }

        using (var context = directory.CreateContext())
        {
            Assert.Equal(16, context.SchemaInfo.Single().Version);
            Assert.False(context.Projects.Single().SyncWithoutRemote);
            Assert.All(context.ManagerSyncRecords.ToList(), r => Assert.False(r.Excluded));
            Assert.All(context.ManagerSyncRecords.ToList(), r => Assert.Equal(0, r.HoldAttempts));
            Assert.Equal(ManagerCycleOutcome.None, context.ManagerSyncStates.Single().LastCycleOutcome);
            Assert.Empty(context.RemovedWorkItemProjectLinks.ToList());
        }
    }

    [Fact]
    public void ExistingHoldsAreClassified()
    {
        using var directory = new TestDirectory();
        SeedVersion15(directory);

        using (var context = directory.CreateContext())
        {
            DatabaseInitializer.Initialize(context);
        }

        using (var context = directory.CreateContext())
        {
            var kinds = context.ManagerSyncRecords.ToList().ToDictionary(r => r.HeldReason ?? "", r => r.HoldKind);
            Assert.Equal(ManagerHoldKind.Validator, kinds[ManagerSyncValidator.RemoteUrlRequired]);
            Assert.Equal(ManagerHoldKind.Rejected, kinds["Manager rejected this feature \"x\": The name field is required."]);
            Assert.Equal(ManagerHoldKind.TooLarge, kinds["Manager refused this feature as too large (HTTP 413)"]);
            Assert.Equal(ManagerHoldKind.ServerError, kinds[ManagerSyncHoldReasons.ServerError]);
            Assert.Equal(ManagerHoldKind.None, kinds[""]);
        }
    }

    [Fact]
    public void RemovedLinkTableEnforcesPair()
    {
        using var directory = new TestDirectory();
        using var context = directory.CreateContext();
        var (project, item, _) = Seed.Feature(context, FeatureStatus.Approval);
        context.RemovedWorkItemProjectLinks.Add(new RemovedWorkItemProjectLink { LinkId = Guid.NewGuid(), WorkItemId = item.Id, ProjectId = project.Id, RemovedAt = DateTime.UtcNow });
        context.SaveChanges();

        context.ChangeTracker.Clear();
        context.RemovedWorkItemProjectLinks.Add(new RemovedWorkItemProjectLink { LinkId = Guid.NewGuid(), WorkItemId = item.Id, ProjectId = project.Id, RemovedAt = DateTime.UtcNow });
        Assert.Throws<DbUpdateException>(() => context.SaveChanges());

        context.ChangeTracker.Clear();
        context.Features.ExecuteDelete();
        context.WorkItems.Where(w => w.Id == item.Id).ExecuteDelete();
        Assert.Empty(context.RemovedWorkItemProjectLinks.ToList());
    }

    [Fact]
    public void UpgradedDatabaseHasTheShapeOfANewOne()
    {
        using var upgraded = new TestDirectory();
        SeedVersion15(upgraded);
        using var fresh = new TestDirectory();

        using var old = upgraded.CreateContext();
        DatabaseInitializer.Initialize(old);
        using var created = fresh.CreateContext();
        DatabaseInitializer.Initialize(created);

        Assert.Equal(SchemaShapes.Describe(created), SchemaShapes.Describe(old));
        foreach (var table in SchemaV16.Tables)
        {
            Assert.Equal(SchemaShapes.ColumnTypes(created, table), SchemaShapes.ColumnTypes(old, table));
        }
    }

    [Fact]
    public void RerunIsIdempotent()
    {
        using var directory = new TestDirectory();
        SeedVersion15(directory);
        using (var context = directory.CreateContext())
        {
            DatabaseInitializer.Initialize(context);
        }

        using (var context = directory.CreateContext())
        {
            SchemaUpgrader.Upgrade(context, 15);
            Assert.Equal(16, context.SchemaInfo.Single().Version);
        }
    }

    [Theory]
    [InlineData("SqlServer")]
    [InlineData("MySql")]
    public void SchemaShapeMatchesModelOnAllProviders(string provider)
    {
        using var context = SchemaShapes.ProviderContext(provider);
        var model = context.GetService<IDesignTimeModel>().Model.GetRelationalModel();
        var sql = context.GetService<ISqlGenerationHelper>();

        var planned = SchemaUpgrader.PlannedSql(context, 15);

        foreach (var (table, name, _) in SchemaV16.Columns)
        {
            var column = model.FindTable(table, null)!.FindColumn(name)!;
            Assert.Contains(planned, c => c.Contains("ALTER TABLE " + sql.DelimitIdentifier(table), StringComparison.Ordinal)
                && c.Contains(sql.DelimitIdentifier(name) + " " + column.StoreType, StringComparison.Ordinal));
        }

        foreach (var table in SchemaV16.Tables)
        {
            Assert.Contains(planned, c => c.Contains("CREATE TABLE " + sql.DelimitIdentifier(table), StringComparison.Ordinal));
        }
    }
}
