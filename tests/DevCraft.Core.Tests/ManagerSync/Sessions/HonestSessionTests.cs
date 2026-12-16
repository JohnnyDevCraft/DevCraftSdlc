using System.Text.Json;
using DevCraft.Core.Domain.ManagerSync;
using DevCraft.Core.ManagerSync;
using DevCraft.Core.ManagerSync.Api;

namespace DevCraft.Core.Tests.ManagerSync.Sessions;

/// <summary>
/// TEST-090 to TEST-097 (WI-151 Phase 8, R12, R18a): a Full or Reconciliation session completes <c>Completed</c> only when
/// every live eligible record was sent and processed, and tells Manager <c>coverage_complete: true</c> only when an
/// inventory check proves it.
/// </summary>
public sealed class HonestSessionTests
{
    private static readonly IReadOnlyList<string> SafeFullSync = [ManagerSyncCapabilities.SafeFullSync];
    private static readonly IReadOnlyList<string> WithInventory = [ManagerSyncCapabilities.SafeFullSync, ManagerSyncCapabilities.SyncInventory];

    [Fact]
    public async Task ChangedAfterScanMakesFullSessionPartial()
    {
        using var db = new ManagerSyncDb();
        var tree = db.AddTree("Shop", "https://github.com/o/shop.git", 1);
        var engine = new ManagerSyncTestEngine(db);
        await engine.Scanner.ScanAsync();

        db.Write(context => context.FeatureDocs.Single(d => d.Id == tree.Doc.Id).Contents = "edited after the scan");
        await engine.Pusher.PushAsync(Request(SafeFullSync, reconcile: true));

        var completion = Assert.Single(engine.Api.Completions).Completion;
        Assert.Equal(ManagerSyncSessionStatus.Partial, completion.Status);
        Assert.DoesNotContain(engine.Api.Batches.SelectMany(b => b.Batch.Records), r => r.SourceId == tree.Doc.Id);
    }

    [Fact]
    public async Task HeldRecordAfterEpochChangeMakesPartial()
    {
        using var db = new ManagerSyncDb();
        var tree = db.AddTree("Shop", "https://github.com/o/shop.git", 1);
        db.Write(context => context.Repos.Single(r => r.Id == tree.Repo.Id).FolderName = new string('f', 300));
        var engine = new ManagerSyncTestEngine(db);

        // A new epoch clears acknowledgments; the held repo was never acknowledged, so the old rule let the session complete.
        await engine.ScanAndPushAsync(SafeFullSync, reconcile: true);

        Assert.NotNull(db.Record(ManagerSyncEntityType.Repos, tree.Repo.Id).HeldReason);
        Assert.Null(db.Record(ManagerSyncEntityType.Repos, tree.Repo.Id).AcknowledgedRevision);
        Assert.Equal(ManagerSyncSessionStatus.Partial, Assert.Single(engine.Api.Completions).Completion.Status);
    }

    /// <summary>
    /// A Full session always sends every type, so a type is "paused" in a Full session only when Manager refuses it with an
    /// epoch conflict during that session: the session is Partial, never Completed.
    /// </summary>
    [Fact]
    public async Task PausedTypeMakesFullSessionPartial()
    {
        using var db = new ManagerSyncDb();
        db.AddTree("Shop", "https://github.com/o/shop.git", 1);
        var engine = new ManagerSyncTestEngine(db);
        engine.Api.OnPutBatch = call => call.Batch.EntityType == "repos"
            ? FakeManagerApi.Fail<ManagerSyncBatchResult>(ManagerSyncErrorKind.EpochConflict, 409, "Source epoch changed for [repos]; a full synchronization is required.")
            : null;

        await engine.ScanAndPushAsync(SafeFullSync, reconcile: true);

        Assert.Equal(ManagerSyncSessionStatus.Partial, Assert.Single(engine.Api.Completions).Completion.Status);
    }

    [Fact]
    public async Task CleanFullSessionCompletes()
    {
        using var db = new ManagerSyncDb();
        db.AddTree("Shop", "https://github.com/o/shop.git", 1);
        var engine = new ManagerSyncTestEngine(db);

        await engine.ScanAndPushAsync(SafeFullSync, reconcile: true);

        var completion = Assert.Single(engine.Api.Completions).Completion;
        Assert.Equal(ManagerSyncSessionStatus.Completed, completion.Status);
        Assert.Null(completion.CoverageComplete);
    }

    [Fact]
    public async Task CoverageNeverDeclaredWithoutInventory()
    {
        using var db = new ManagerSyncDb();
        db.AddTree("Shop", "https://github.com/o/shop.git", 1);
        var engine = new ManagerSyncTestEngine(db);

        await engine.ScanAndPushAsync(SafeFullSync, reconcile: true);

        var completion = Assert.Single(engine.Api.Completions).Completion;
        Assert.Empty(engine.Api.InventoryCalls);
        Assert.DoesNotContain("coverage_complete", JsonSerializer.Serialize(completion, ManagerSyncJson.Options), StringComparison.Ordinal);
        Assert.Equal("{\"status\":\"Completed\"}", JsonSerializer.Serialize(completion, ManagerSyncJson.Options));
    }

    [Fact]
    public async Task CoverageForbiddenWhenExcludedRecordIsOnManager()
    {
        using var db = new ManagerSyncDb();
        var tree = db.AddTree("Shop", "https://github.com/o/shop.git", 1);
        var local = db.AddTree("Local", "", 2);
        var engine = new ManagerSyncTestEngine(db);
        var managerHolds = Ids(tree).Append(local.Project.Id).ToHashSet();
        engine.Api.OnInventory = (type, cursor) => Page(managerHolds);

        await engine.ScanAndPushAsync(WithInventory, reconcile: true);

        var completion = Assert.Single(engine.Api.Completions).Completion;
        Assert.Equal(ManagerSyncSessionStatus.Completed, completion.Status);
        Assert.Null(completion.CoverageComplete);
        Assert.DoesNotContain(engine.Api.Batches.SelectMany(b => b.Batch.Records), r => r.SourceId == local.Project.Id);
    }

    [Fact]
    public async Task CoverageDeclaredOnlyWhenProvable()
    {
        using var db = new ManagerSyncDb();
        var tree = db.AddTree("Shop", "https://github.com/o/shop.git", 1);
        var engine = new ManagerSyncTestEngine(db);
        var gone = Guid.NewGuid();
        engine.Api.OnInventory = (type, cursor) => Page([.. Ids(tree), gone]);

        await engine.ScanAndPushAsync(WithInventory, reconcile: true);

        var completion = Assert.Single(engine.Api.Completions).Completion;
        Assert.Equal(ManagerSyncSessionStatus.Completed, completion.Status);
        Assert.True(completion.CoverageComplete);
        Assert.Contains("\"coverage_complete\":true", JsonSerializer.Serialize(completion, ManagerSyncJson.Options), StringComparison.Ordinal);
        Assert.NotEmpty(engine.Api.InventoryCalls);
    }

    [Fact]
    public async Task HeldRecordRemovesCoverageDeclaration()
    {
        using var db = new ManagerSyncDb();
        var tree = db.AddTree("Shop", "https://github.com/o/shop.git", 1);
        db.Write(context => context.Repos.Single(r => r.Id == tree.Repo.Id).FolderName = new string('f', 300));
        var engine = new ManagerSyncTestEngine(db);
        engine.Api.OnInventory = (type, cursor) => Page(Ids(tree));

        await engine.ScanAndPushAsync(WithInventory, reconcile: true);

        var completion = Assert.Single(engine.Api.Completions).Completion;
        Assert.Equal(ManagerSyncSessionStatus.Partial, completion.Status);
        Assert.Null(completion.CoverageComplete);
    }

    [Fact]
    public async Task InventoryFailureLeavesCoverageUndeclared()
    {
        using var db = new ManagerSyncDb();
        db.AddTree("Shop", "https://github.com/o/shop.git", 1);
        var engine = new ManagerSyncTestEngine(db);
        engine.Api.InventoryFailure = new ManagerSyncError(ManagerSyncErrorKind.ServerFailure, 503, "down");

        await engine.ScanAndPushAsync(WithInventory, reconcile: true);

        var completion = Assert.Single(engine.Api.Completions).Completion;
        Assert.Equal(ManagerSyncSessionStatus.Completed, completion.Status);
        Assert.Null(completion.CoverageComplete);
    }

    [Fact]
    public async Task IncrementalSessionNeverDeclaresCoverage()
    {
        using var db = new ManagerSyncDb();
        db.AddTree("Shop", "https://github.com/o/shop.git", 1);
        var engine = new ManagerSyncTestEngine(db);

        await engine.ScanAndPushAsync(WithInventory);

        Assert.Null(Assert.Single(engine.Api.Completions).Completion.CoverageComplete);
        Assert.Empty(engine.Api.InventoryCalls);
    }

    [Fact]
    public async Task SupersededEpochConflictStartsNoFullSession()
    {
        const string sentence = "This source epoch has been superseded by a newer one for this installation.";
        var classified = ManagerSyncErrorClassifier.Classify(409, JsonSerializer.Serialize(new { message = sentence }));
        Assert.Equal(ManagerSyncErrorKind.Conflict, classified.Kind);

        using var db = new ManagerSyncDb();
        db.AddTree("Shop", "https://github.com/o/shop.git", 1);
        var engine = new ManagerSyncTestEngine(db);
        engine.Api.OnPutBatch = call => FakeManagerApi.Fail<ManagerSyncBatchResult>(classified.Kind, 409, sentence);

        var outcome = await engine.ScanAndPushAsync(SafeFullSync);

        Assert.Equal([ManagerSyncType.Incremental], engine.Api.SessionRequests.Select(r => r.SyncType));
        Assert.Equal(ManagerSyncErrorKind.Conflict, outcome.Error?.Kind);
        Assert.Empty(engine.Pusher.PausedTypes);
    }

    private static ManagerPushRequest Request(IReadOnlyList<string> capabilities, bool reconcile = false) =>
        new(ManagerSyncTestEngine.Context, ManagerSyncTestEngine.Context.Origin.ToString(), ManagerSyncTestEngine.Epoch, capabilities, true, reconcile);

    private static IEnumerable<Guid> Ids(ProjectTree tree) =>
        tree.Dependents.Select(d => d.Id).Append(tree.Project.Id).Append(tree.WorkItem.Id);

    private static ManagerSyncInventoryPage Page(IEnumerable<Guid> ids) =>
        new([.. ids.Select(id => new ManagerSyncInventoryRecord(id, 1, ManagerSyncTestEngine.Epoch, "live"))], null);
}
