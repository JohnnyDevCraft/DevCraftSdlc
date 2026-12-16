using DevCraft.Core.Domain.ManagerSync;
using DevCraft.Core.ManagerSync;
using DevCraft.Core.ManagerSync.Api;

namespace DevCraft.Core.Tests.ManagerSync.Holds;

/// <summary>TEST-061 (TASK-056, R11): the inventory lists acknowledged records Manager lacks, only when Manager offers it.</summary>
public class ManagerInventoryReaderTests
{
    [Fact]
    public async Task InventoryListsMissingCandidatesOnlyWithCapability()
    {
        using var db = new ManagerSyncDb();
        var items = Enumerable.Range(1, 5).Select(i => new Domain.WorkItem { Number = i, Name = $"Item {i}", DateCreated = ManagerSyncDb.Start }).ToList();
        db.Write(context => context.WorkItems.AddRange(items));
        var engine = new ManagerSyncTestEngine(db);
        await engine.ScanAndPushAsync();
        var ids = items.Select(i => i.Id).Order().ToList();
        // Manager: ids[0] and ids[1] live on page one; ids[2] deleted and ids[4] live on page two; ids[3] missing.
        engine.Api.OnInventory = (type, cursor) => type != "work_items"
            ? new ManagerSyncInventoryPage([], null)
            : cursor is null
                ? new ManagerSyncInventoryPage([Live(ids[0]), Live(ids[1])], ids[1].ToString())
                : new ManagerSyncInventoryPage([new ManagerSyncInventoryRecord(ids[2], 1, null, "source-deleted"), Live(ids[4])], null);
        var reader = new ManagerInventoryReader(engine.Api, db);

        var result = await reader.CandidatesAsync(ManagerSyncTestEngine.Context, [ManagerSyncCapabilities.SyncInventory]);

        Assert.True(result.Available);
        Assert.Equal([ids[2], ids[3]], result.Candidates.Select(c => c.SourceId).Order());
        Assert.All(result.Candidates, c => Assert.Equal(ManagerSyncEntityType.WorkItems, c.EntityType));
        Assert.Contains(engine.Api.InventoryCalls, c => c.EntityType == "work_items" && c.Cursor == ids[1].ToString());
        // It never resends by itself.
        Assert.All(db.Records(), r => Assert.Equal(r.Revision, r.AcknowledgedRevision));

        engine.Api.InventoryCalls.Clear();
        var without = await reader.CandidatesAsync(ManagerSyncTestEngine.Context, []);

        Assert.False(without.Available);
        Assert.NotNull(without.Reason);
        Assert.Empty(without.Candidates);
        Assert.Empty(engine.Api.InventoryCalls);
    }

    [Fact]
    public async Task InventoryFailureListsNothing()
    {
        using var db = new ManagerSyncDb();
        db.AddTree("Shop", "https://github.com/o/shop.git", 1);
        var engine = new ManagerSyncTestEngine(db);
        await engine.ScanAndPushAsync();
        engine.Api.InventoryFailure = new ManagerSyncError(ManagerSyncErrorKind.ServerFailure, 500, "down");

        var result = await new ManagerInventoryReader(engine.Api, db).CandidatesAsync(ManagerSyncTestEngine.Context, [ManagerSyncCapabilities.SyncInventory]);

        Assert.False(result.Available);
        Assert.Empty(result.Candidates);
    }

    private static ManagerSyncInventoryRecord Live(Guid id) => new(id, 1, ManagerSyncTestEngine.Epoch, "live");
}
