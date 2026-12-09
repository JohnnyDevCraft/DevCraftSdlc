using DevCraft.Core.Domain.ManagerSync;
using DevCraft.Core.ManagerSync;
using DevCraft.Core.ManagerSync.Api;

namespace DevCraft.Core.Tests.ManagerSync;

/// <summary>
/// TASK-104 (R5, R13): the background sync loop that <c>ManagerSyncService</c> hosts. The hosted service only starts
/// <see cref="ManagerSyncLoop"/> (unless <c>DEVCRAFT_DISABLE_LOOP</c> is set), so the loop is tested here with a fake delay.
/// </summary>
public class ManagerSyncServiceTests
{
    /// <summary>TEST-109 (R5): the interval is read from the database before each wait, so a change applies without a restart.</summary>
    [Fact]
    public async Task IntervalAppliesWithoutRestart()
    {
        using var db = new ManagerSyncDb();
        var cycle = new ScriptedManagerSyncCycle();
        await using var harness = new ManagerSyncLoopHarness(db, cycle);
        await harness.SetIntervalAsync(60);
        harness.Start();

        Assert.Equal(TimeSpan.FromSeconds(60), await harness.Delay.WaitForAsync(1));

        await harness.SetIntervalAsync(15);
        harness.Delay.Elapse();

        Assert.Equal(TimeSpan.FromSeconds(15), await harness.Delay.WaitForAsync(2));
        Assert.Equal(2, cycle.Calls.Count);
    }

    /// <summary>TEST-110: Sync Now (and any direct cycle request) during a running cycle waits for it; never two at once.</summary>
    [Fact]
    public async Task NoOverlappingCycles()
    {
        using var db = new ManagerSyncDb();
        var cycle = new ScriptedManagerSyncCycle { Hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously) };
        await using var harness = new ManagerSyncLoopHarness(db, cycle);
        harness.Start();
        await ManagerSyncEventually.TrueAsync(() => cycle.Calls.Count == 1, "the first cycle never started");

        harness.Wakeup.Wake();
        harness.Wakeup.Wake();
        var direct = harness.Loop.RunCycleAsync(reconcile: false, CancellationToken.None);
        await Task.Delay(100);

        Assert.Single(cycle.Calls);
        Assert.False(direct.IsCompleted);

        cycle.Hold.SetResult();
        await direct;
        await ManagerSyncEventually.TrueAsync(() => cycle.Calls.Count == 3, "the woken cycle never ran");
        await harness.Delay.WaitForAsync(1);

        Assert.Equal(1, cycle.MaxConcurrent);
        Assert.Equal(3, cycle.Calls.Count);
    }

    /// <summary>TEST-111 (R5): failures back off from the interval, doubling to a 15 minute cap, and a success resets it.</summary>
    [Fact]
    public async Task BackoffBoundedAndResets()
    {
        using var db = new ManagerSyncDb();
        var cycle = new ScriptedManagerSyncCycle
        {
            Results = n => n < 6 ? ManagerSyncCycleResult.Failed("Manager failed with HTTP 503; sync will retry later.") : ManagerSyncCycleResult.Succeeded(),
        };
        await using var harness = new ManagerSyncLoopHarness(db, cycle);
        await harness.SetIntervalAsync(60);
        await harness.ConnectAsync();
        harness.Start();

        var waits = new List<TimeSpan>();
        for (var n = 1; n <= 7; n++)
        {
            waits.Add(await harness.Delay.WaitForAsync(n));
            if (n == 3)
            {
                var state = await harness.States.GetAsync();
                Assert.Equal(3, state.BackoffLevel);
                Assert.Equal(ManagerSyncDb.Start.AddSeconds(480), state.NextAttemptAt);
            }

            harness.Delay.Elapse();
        }

        Assert.Equal([120, 240, 480, 900, 900, 900, 60], waits.Select(w => w.TotalSeconds));
        await ManagerSyncEventually.TrueAsync(() => cycle.Calls.Count == 8, "the cycle after the success never ran");
        var reset = await harness.States.GetAsync();
        Assert.Equal(0, reset.BackoffLevel);

        // Jitter only ever shortens a wait, by at most a fifth, and never below the interval or above the cap.
        var interval = TimeSpan.FromSeconds(60);
        var jittered = new ManagerSyncBackoff(() => 1);
        Assert.Equal(TimeSpan.FromSeconds(96), jittered.Delay(interval, 1));
        Assert.Equal(TimeSpan.FromSeconds(720), jittered.Delay(interval, 10));
        var random = new ManagerSyncBackoff();
        for (var level = 1; level < 40; level++)
        {
            var wait = random.Delay(interval, level);
            Assert.InRange(wait, interval, ManagerSyncBackoff.Cap);
        }

        // An interval longer than the cap is never shortened by a failure.
        Assert.Equal(TimeSpan.FromHours(1), new ManagerSyncBackoff(() => 0).Delay(TimeSpan.FromHours(1), 3));
    }

    /// <summary>
    /// TEST-112 (R13): Manager answering 403 disconnected or disabled stops the loop with the reason shown; no timer runs
    /// until the operator acts (Sync Now here), and local work carries on.
    /// </summary>
    [Theory]
    [InlineData(ManagerSyncErrorKind.Disconnected, ManagerSyncErrorMessages.Disconnected, ManagerSyncConnectionStatus.Disconnected)]
    [InlineData(ManagerSyncErrorKind.Disabled, ManagerSyncErrorMessages.Disabled, ManagerSyncConnectionStatus.Disabled)]
    public async Task StopsOnDisconnectedOrDisabled(ManagerSyncErrorKind kind, string message, ManagerSyncConnectionStatus expected)
    {
        using var db = new ManagerSyncDb();
        db.AddTree("Shop", "https://github.com/o/shop.git", 1);
        var sync = new ManagerSyncCycleHarness(db);
        sync.Api.OnHeartbeat = () => FakeManagerApi.Fail<ManagerSyncHeartbeatResult>(kind, 403, message);
        await sync.ConnectAsync();
        await using var harness = new ManagerSyncLoopHarness(db, sync.Cycle);
        harness.Start();

        await ManagerSyncEventually.TrueAsync(() => Heartbeats(sync) == 1, "the first cycle never ran");
        // The heartbeat counter moves when the fake API is called; the cycle saves the stop status after that. Wait
        // for the saved status instead of a fixed sleep, which raced the save on slow CI runners.
        await ManagerSyncEventually.TrueAsync(
            async () => (await sync.StateAsync()).ConnectionStatus == expected, $"the cycle never saved {expected}");
        await Task.Delay(200);

        var state = await sync.StateAsync();
        Assert.Equal(expected, state.ConnectionStatus);
        Assert.Contains(message, state.LastError);
        Assert.Null(state.NextAttemptAt);
        Assert.Empty(harness.Delay.Requested);
        Assert.Equal(1, Heartbeats(sync));

        // Local work is untouched: the database still takes writes and the settings still read.
        db.AddTree("Garden", "https://github.com/o/garden.git", 2);
        Assert.Equal(60, (await harness.Settings.GetAsync()).IntervalSeconds);

        // The operator acts (Sync Now): exactly one more cycle, which stops again.
        harness.Wakeup.Wake();
        await ManagerSyncEventually.TrueAsync(() => Heartbeats(sync) == 2, "Sync Now did not run a cycle");
        await Task.Delay(200);
        Assert.Equal(2, Heartbeats(sync));
        Assert.Empty(harness.Delay.Requested);
    }

    /// <summary>
    /// TEST-113: Manager is down, the service restarts in the middle of the outage and more local changes arrive. After
    /// the restart the backoff carries on where it was, and once Manager recovers every pending change is sent exactly once.
    /// </summary>
    [Fact]
    public async Task ManagerDowntimeAndRestart()
    {
        using var db = new ManagerSyncDb();
        db.AddTree("Shop", "https://github.com/o/shop.git", 1);
        var api = new FakeManagerApi();
        Down(api, true);
        var before = new ManagerSyncCycleHarness(db, api);
        await before.ConnectAsync();

        await using (var first = new ManagerSyncLoopHarness(db, before.Cycle))
        {
            await first.SetIntervalAsync(60);
            first.Start();
            Assert.Equal(TimeSpan.FromSeconds(120), await first.Delay.WaitForAsync(1));
            first.Delay.Elapse();
            Assert.Equal(TimeSpan.FromSeconds(240), await first.Delay.WaitForAsync(2));
        }

        // Stopped mid-outage; a second project arrives while the service is down.
        db.AddTree("Garden", "https://github.com/o/garden.git", 2);
        var after = new ManagerSyncCycleHarness(db, api);
        await using var second = new ManagerSyncLoopHarness(db, after.Cycle);
        second.Start();

        Assert.Equal(TimeSpan.FromSeconds(480), await second.Delay.WaitForAsync(1));
        Assert.Empty(api.ProcessedRecords);

        Down(api, false);
        second.Delay.Elapse();
        Assert.Equal(TimeSpan.FromSeconds(60), await second.Delay.WaitForAsync(2));

        var sent = api.Batches.Where(b => b.Processed).SelectMany(b => b.Batch.Records.Select(r => (b.Batch.EntityType, r.SourceId))).GroupBy(r => r).ToList();
        Assert.Equal(14, sent.Count);
        Assert.All(sent, g => Assert.Single(g));
        Assert.Empty(await after.Engine.Outbox.PendingAsync());

        // Nothing is sent twice on the next cycle.
        var batches = api.Batches.Count;
        second.Delay.Elapse();
        await second.Delay.WaitForAsync(3);
        Assert.Equal(batches, api.Batches.Count);
        var state = await after.StateAsync();
        Assert.Equal(ManagerSyncConnectionStatus.Connected, state.ConnectionStatus);
        Assert.Equal(0, state.BackoffLevel);
    }

    /// <summary>
    /// TEST-114, loop half (R25): a Reconcile request makes the next cycle send one Reconciliation session with every type
    /// when Manager publishes <c>safe-full-sync</c>; without it none is sent and the reason is shown. The API half is
    /// <c>ManagerReconcileApiTests</c> (Service tests).
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ReconcileRequestSendsReconciliationSession(bool capable)
    {
        using var db = new ManagerSyncDb();
        db.AddTree("Shop", "https://github.com/o/shop.git", 1);
        var sync = new ManagerSyncCycleHarness(db);
        await sync.ConnectAsync(capable ? [ManagerSyncCapabilities.SafeFullSync] : []);
        await using var harness = new ManagerSyncLoopHarness(db, sync.Cycle);
        harness.Start();
        await harness.Delay.WaitForAsync(1);
        Assert.DoesNotContain(sync.Api.SessionRequests, r => r.SyncType == ManagerSyncType.Reconciliation);

        harness.Wakeup.RequestReconcile();
        await harness.Delay.WaitForAsync(2);

        var reconciliations = sync.Api.SessionRequests.Where(r => r.SyncType == ManagerSyncType.Reconciliation).ToList();
        if (capable)
        {
            Assert.Single(reconciliations);
            var session = sync.Api.Sessions.Single(s => s.SyncType == ManagerSyncType.Reconciliation).Id;
            Assert.Equal(8, sync.Api.Batches.Count(b => b.SessionId == session));
        }
        else
        {
            Assert.Empty(reconciliations);
            Assert.Equal(ManagerSyncMessages.ReconcileNeedsNewerManager, (await sync.StateAsync()).LastError);
        }

        // The request is used once: the next cycle is an ordinary one.
        harness.Delay.Elapse();
        await harness.Delay.WaitForAsync(3);
        Assert.Equal(capable ? 1 : 0, sync.Api.SessionRequests.Count(r => r.SyncType == ManagerSyncType.Reconciliation));
    }

    private static void Down(FakeManagerApi api, bool down)
    {
        const string message = "Manager failed with HTTP 503; sync will retry later.";
        api.OnHeartbeat = down ? () => FakeManagerApi.Fail<ManagerSyncHeartbeatResult>(ManagerSyncErrorKind.ServerFailure, 503, message) : null;
        api.OnCreateSession = down ? _ => FakeManagerApi.Fail<ManagerSyncSession>(ManagerSyncErrorKind.ServerFailure, 503, message) : null;
        api.OnPutBatch = down ? _ => FakeManagerApi.Fail<ManagerSyncBatchResult>(ManagerSyncErrorKind.ServerFailure, 503, message) : null;
    }

    private static int Heartbeats(ManagerSyncCycleHarness sync) => sync.Api.Calls.Count(c => c == "heartbeat");
}
