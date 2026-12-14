using DevCraft.Core.Domain.ManagerSync;
using DevCraft.Core.ManagerSync;

namespace DevCraft.Core.Tests.ManagerSync.Holds;

/// <summary>TEST-059 (TASK-054, R10): the operator's retry clears exactly the holds in scope, and the push sends parents first.</summary>
public class ManagerHoldRetryTests
{
    [Fact]
    public async Task OperatorRetryScopesAndParentOrder()
    {
        using var db = new ManagerSyncDb();
        var shop = db.AddTree("Shop", "https://github.com/o/shop.git", 1);
        var other = db.AddTree("Other", "https://github.com/o/other.git", 2);
        var engine = new ManagerSyncTestEngine(db);
        await engine.Scanner.ScanAsync();
        foreach (var (type, id) in Held(shop).Append((ManagerSyncEntityType.Features, other.Feature.Id)).Append((ManagerSyncEntityType.FeatureDocs, other.Doc.Id)))
        {
            await engine.Store.SetHeldAsync(type, id, new ManagerHold(ManagerHoldKind.Rejected, "Manager rejected this record: invalid."));
        }

        var retry = new ManagerHoldRetry(db, engine.Scanner);

        Assert.Equal(1, await retry.RetryAsync(ManagerHoldRetryRequest.ForRecord(ManagerSyncEntityType.FeatureDocs, other.Doc.Id)));
        Assert.Null(db.Record(ManagerSyncEntityType.FeatureDocs, other.Doc.Id).HeldReason);
        Assert.Equal(5, db.Held().Count);

        Assert.Equal(4, await retry.RetryAsync(ManagerHoldRetryRequest.ForProject(shop.Project.Id)));
        Assert.Equal([other.Feature.Id], db.Held().Select(r => r.SourceId));
        Assert.All(Held(shop), h =>
        {
            var row = db.Record(h.Type, h.Id);
            Assert.Equal(ManagerHoldKind.None, row.HoldKind);
            Assert.Equal(0, row.HoldAttempts);
            Assert.Null(row.NextAttemptAt);
        });

        Assert.Equal(1, await retry.RetryAsync(ManagerHoldRetryRequest.All()));
        Assert.Empty(db.Held());

        await engine.ScanAndPushAsync();
        var order = engine.Api.Batches.Select(b => ManagerSyncEntityTypes.Rank(Type(b.Batch.EntityType))).ToList();
        Assert.Equal(order.Order(), order);
        Assert.All(db.Records(), r => Assert.Equal(r.Revision, r.AcknowledgedRevision));
    }

    [Fact]
    public async Task RetryLeavesExcludedRowsAlone()
    {
        using var db = new ManagerSyncDb();
        var shop = db.AddTree("Shop", "https://github.com/o/shop.git", 1);
        var engine = new ManagerSyncTestEngine(db);
        await engine.Scanner.ScanAsync();
        await engine.Store.SetHeldAsync(ManagerSyncEntityType.Features, shop.Feature.Id, new ManagerHold(ManagerHoldKind.Rejected, "Manager rejected this feature."));
        db.Write(context => context.ManagerSyncRecords.Single(r => r.SourceId == shop.Feature.Id).Excluded = true);

        Assert.Equal(0, await new ManagerHoldRetry(db, engine.Scanner).RetryAsync(ManagerHoldRetryRequest.All()));
        Assert.NotNull(db.Record(ManagerSyncEntityType.Features, shop.Feature.Id).HeldReason);
    }

    private static IEnumerable<(ManagerSyncEntityType Type, Guid Id)> Held(ProjectTree tree) =>
    [
        (ManagerSyncEntityType.Projects, tree.Project.Id),
        (ManagerSyncEntityType.Repos, tree.Repo.Id),
        (ManagerSyncEntityType.Features, tree.Feature.Id),
        (ManagerSyncEntityType.FeatureDocs, tree.Doc.Id),
    ];

    private static ManagerSyncEntityType Type(string wire) =>
        ManagerSyncEntityTypes.DependencyOrder.Single(t => ManagerSyncEntityTypes.WireName(t) == wire);
}
