using DevCraft.Core.ManagerSync;
using DevCraft.Core.ManagerSync.Api;

namespace DevCraft.Core.Tests.ManagerSync;

/// <summary>The push side of the sync engine wired over a disposable database and a <see cref="FakeManagerApi"/>.</summary>
internal sealed class ManagerSyncTestEngine
{
    public static readonly Guid InstallationKey = Guid.Parse("11111111-2222-4333-8444-555555555555");

    public ManagerSyncTestEngine(ManagerSyncDb db, FakeManagerApi? api = null, ManagerBatchFailureTracker? tracker = null)
    {
        Db = db;
        Api = api ?? new FakeManagerApi();
        Tracker = tracker ?? new ManagerBatchFailureTracker();
        Scanner = db.Scanner();
        Store = db.Store();
        Outbox = new ManagerOutbox(db, ManagerSyncGraph.Mapper(), db.Clock);
        Runner = new ManagerSessionRunner(Api, new ManagerBatchBuilder(), Store, Tracker);
        Pusher = new ManagerSyncPusher(Outbox, Runner, Tracker, new ManagerCoverageCheck(Api, db));
    }

    public ManagerSyncDb Db { get; }

    public FakeManagerApi Api { get; }

    public ManagerBatchFailureTracker Tracker { get; }

    public ManagerChangeScanner Scanner { get; }

    public ManagerSyncRecordStore Store { get; }

    public ManagerOutbox Outbox { get; }

    public ManagerSessionRunner Runner { get; }

    public ManagerSyncPusher Pusher { get; }

    public static ManagerSyncCallContext Context { get; } = new(new Uri("https://manager.example.test"), "access-token", InstallationKey);

    public static Guid Epoch { get; } = Guid.Parse("C0FFEE00-1234-4ABC-9DEF-00112233AABB");

    /// <summary>Scans, then runs one Incremental session with every pending record.</summary>
    public async Task<ManagerSessionOutcome> ScanAndRunAsync(bool heartbeatHealthy = true)
    {
        await Scanner.ScanAsync();
        var pending = await Outbox.PendingAsync();
        return await Runner.RunAsync(new ManagerSessionPlan(Context, Epoch, ManagerSyncType.Incremental, pending, heartbeatHealthy));
    }

    /// <summary>Scans, then pushes as a cycle would.</summary>
    public async Task<ManagerPushOutcome> ScanAndPushAsync(IReadOnlyList<string>? capabilities = null, bool heartbeatHealthy = true, bool reconcile = false)
    {
        await Scanner.ScanAsync();
        return await Pusher.PushAsync(new ManagerPushRequest(Context, Context.Origin.ToString(), Epoch, capabilities ?? [], heartbeatHealthy, reconcile));
    }
}
