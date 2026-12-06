using DevCraft.Core.Domain.ManagerSync;
using DevCraft.Core.ManagerSync;
using DevCraft.Core.ManagerSync.Api;

namespace DevCraft.Core.Tests.ManagerSync;

/// <summary>TEST-106 to TEST-108 (TASK-102, R21, R24, R25, D4): which session type is sent when.</summary>
public class ManagerSessionTypeTests
{
    private static readonly IReadOnlyList<string> SafeFullSync = [ManagerSyncCapabilities.SafeFullSync];

    [Fact]
    public async Task EpochConflictWithoutCapabilityStops()
    {
        using var db = new ManagerSyncDb();
        var tree = db.AddTree("Shop", "https://github.com/o/shop.git", 1);
        var engine = new ManagerSyncTestEngine(db);
        await engine.ScanAndPushAsync();
        db.Write(context => context.Projects.Single(p => p.Id == tree.Project.Id).Name = "Shop 2");
        engine.Api.OnPutBatch = call => call.Batch.EntityType == "projects"
            ? FakeManagerApi.Fail<ManagerSyncBatchResult>(ManagerSyncErrorKind.EpochConflict, 409, "Source epoch changed for [projects]; a full synchronization is required.")
            : null;

        var outcome = await engine.ScanAndPushAsync();

        Assert.DoesNotContain(engine.Api.SessionRequests, r => r.SyncType != ManagerSyncType.Incremental);
        Assert.Equal(ManagerSyncMessages.FullSyncNeeded, outcome.Reason);
        Assert.Contains(ManagerSyncEntityType.Projects, engine.Pusher.PausedTypes);
        Assert.Contains(ManagerSyncEntityType.Features, engine.Pusher.PausedTypes);
        Assert.DoesNotContain(ManagerSyncEntityType.WorkItems, engine.Pusher.PausedTypes);

        // Paused types are not pushed again; unrelated types still are.
        var batchesBefore = engine.Api.Batches.Count;
        db.Write(context => context.WorkItems.Single(w => w.Id == tree.WorkItem.Id).Name = "Renamed work");
        var next = await engine.ScanAndPushAsync();
        var sent = engine.Api.Batches.Skip(batchesBefore).ToList();
        Assert.Equal(["work_items"], sent.Select(b => b.Batch.EntityType));
        Assert.Equal(ManagerSyncMessages.FullSyncNeeded, next.Reason);
        Assert.DoesNotContain(engine.Api.SessionRequests, r => r.SyncType != ManagerSyncType.Incremental);
    }

    [Fact]
    public async Task EpochConflictWithCapabilityRunsFull()
    {
        using var db = new ManagerSyncDb();
        var tree = db.AddTree("Shop", "https://github.com/o/shop.git", 1);
        var engine = new ManagerSyncTestEngine(db);
        await engine.ScanAndPushAsync(SafeFullSync);
        db.Write(context => context.Projects.Single(p => p.Id == tree.Project.Id).Name = "Shop 2");
        engine.Api.OnPutBatch = call => engine.Api.SessionRequests[^1].SyncType == ManagerSyncType.Incremental && call.Batch.EntityType == "projects"
            ? FakeManagerApi.Fail<ManagerSyncBatchResult>(ManagerSyncErrorKind.EpochConflict, 409, "Source epoch changed for [projects]; a full synchronization is required.")
            : null;
        var batchesBefore = engine.Api.Batches.Count;

        var outcome = await engine.ScanAndPushAsync(SafeFullSync);

        Assert.Single(engine.Api.SessionRequests, r => r.SyncType == ManagerSyncType.Full);
        var full = engine.Api.Sessions.Single(s => s.SyncType == ManagerSyncType.Full);
        var fullBatches = engine.Api.Batches.Skip(batchesBefore).Where(b => b.SessionId == full.Id).ToList();
        Assert.Equal(ManagerSyncEntityTypes.DependencyOrder.Select(ManagerSyncEntityTypes.WireName), fullBatches.Select(b => b.Batch.EntityType));
        Assert.Empty(fullBatches.Single(b => b.Batch.EntityType == "repo_groups").Batch.Records);
        Assert.Equal(7, fullBatches.Sum(b => b.Batch.Records.Count));
        Assert.Equal(ManagerSyncSessionStatus.Completed, engine.Api.Completions[^1].Completion.Status);
        Assert.Null(outcome.Reason);
        Assert.Null(outcome.Error);
        Assert.Empty(engine.Pusher.PausedTypes);
    }

    [Fact]
    public async Task CapabilityAppearingLaterRunsTheFullSync()
    {
        using var db = new ManagerSyncDb();
        var tree = db.AddTree("Shop", "https://github.com/o/shop.git", 1);
        var engine = new ManagerSyncTestEngine(db);
        await engine.ScanAndPushAsync();
        db.Write(context => context.Projects.Single(p => p.Id == tree.Project.Id).Name = "Shop 2");
        engine.Api.OnPutBatch = call => engine.Api.SessionRequests[^1].SyncType == ManagerSyncType.Incremental && call.Batch.EntityType == "projects"
            ? FakeManagerApi.Fail<ManagerSyncBatchResult>(ManagerSyncErrorKind.EpochConflict, 409, "Source epoch changed for [projects]; a full synchronization is required.")
            : null;
        await engine.ScanAndPushAsync();

        var outcome = await engine.ScanAndPushAsync(SafeFullSync);

        Assert.Equal(ManagerSyncType.Full, engine.Api.SessionRequests[^1].SyncType);
        Assert.Null(outcome.Reason);
        Assert.Empty(engine.Pusher.PausedTypes);
        Assert.Empty(await engine.Outbox.PendingAsync());
    }

    [Fact]
    public async Task FullIsPartialWhileARecordManagerKnowsIsHeld()
    {
        using var db = new ManagerSyncDb();
        var project = db.AddProject();
        var engine = new ManagerSyncTestEngine(db);
        await engine.ScanAndPushAsync(SafeFullSync);
        db.Write(context => context.Projects.Single(p => p.Id == project.Id).Name = new string('n', 401));

        await engine.ScanAndPushAsync(SafeFullSync, reconcile: true);

        // Completing it would let Manager delete the copy it holds of the held project.
        Assert.Equal(ManagerSyncType.Reconciliation, engine.Api.SessionRequests[^1].SyncType);
        Assert.Equal(ManagerSyncSessionStatus.Partial, engine.Api.Completions[^1].Completion.Status);
    }

    [Fact]
    public async Task FirstUploadIsIncrementalSnapshot()
    {
        using var db = new ManagerSyncDb();
        var tree = db.AddTree("Shop", "https://github.com/o/shop.git", 1);
        var localOnly = db.AddProject("Local", remoteUrl: "");
        var engine = new ManagerSyncTestEngine(db);

        var first = await engine.ScanAndPushAsync(SafeFullSync);

        Assert.Equal([ManagerSyncType.Incremental], engine.Api.SessionRequests.Select(r => r.SyncType));
        var sent = engine.Api.Batches.SelectMany(b => b.Batch.Records).Select(r => r.SourceId).ToHashSet();
        Assert.Equal(tree.Dependents.Select(d => d.Id).Append(tree.Project.Id).Append(tree.WorkItem.Id).ToHashSet(), sent);
        Assert.DoesNotContain(localOnly.Id, sent);
        Assert.Null(first.Error);

        await engine.ScanAndPushAsync(SafeFullSync);
        Assert.Single(engine.Api.SessionRequests);

        db.Write(context => context.FeatureDocs.Single(d => d.Id == tree.Doc.Id).Contents = "changed spec");
        await engine.ScanAndPushAsync(SafeFullSync);
        Assert.Equal(2, engine.Api.SessionRequests.Count);
        var last = engine.Api.Batches.Where(b => b.SessionId == engine.Api.Sessions[1].Id).ToList();
        Assert.Equal([tree.Doc.Id], last.SelectMany(b => b.Batch.Records).Select(r => r.SourceId));
    }

    [Fact]
    public async Task ReconcileNeedsTheCapability()
    {
        using var db = new ManagerSyncDb();
        db.AddProject();
        var engine = new ManagerSyncTestEngine(db);

        var refused = await engine.ScanAndPushAsync(reconcile: true);

        Assert.True(refused.ReconcileRefused);
        Assert.Equal(ManagerSyncMessages.ReconcileNeedsNewerManager, refused.Reason);
        Assert.Equal([ManagerSyncType.Incremental], engine.Api.SessionRequests.Select(r => r.SyncType));
    }
}
