using DevCraft.Core.Domain.ManagerSync;
using DevCraft.Core.Logging;
using DevCraft.Core.ManagerSync.Connection;
using Microsoft.Extensions.Logging;

namespace DevCraft.Core.ManagerSync;

/// <summary>
/// The background sync loop that <c>ManagerSyncService</c> hosts (TASK-104, R5, R13). It runs a cycle, then reads the
/// interval from the database and waits: the interval after a success, a <see cref="ManagerSyncBackoff"/> wait after a
/// failure (the failure count is kept in the state row, so a restart does not reset it), and no timer at all after a stop
/// (reconnect required, disconnected, disabled or not connected) until the operator acts. Any wait ends early on a
/// <see cref="ManagerSyncWakeup"/> signal (Sync Now, settings change, Connect, Reconcile). Cycles never overlap.
/// </summary>
public sealed class ManagerSyncLoop(
    IManagerSyncCycle cycle,
    ManagerSyncSettingsStore settingsStore,
    ManagerSyncStateStore stateStore,
    ManagerSyncWakeup wakeup,
    IManagerSyncDelay delay,
    ManagerSyncBackoff backoff,
    IServiceActivityLog log,
    IClock clock)
{
    private const string Category = "Manager";

    private readonly SemaphoreSlim _gate = new(1, 1);

    public async Task RunAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            TimeSpan? wait;
            try
            {
                var result = await RunCycleAsync(wakeup.TakeReconcile(), stoppingToken);
                wait = await ScheduleAsync(result, stoppingToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                log.Log(LogLevel.Error, Category, "sync-loop-failed",
                    $"The Manager sync loop failed unexpectedly ({exception.GetType().Name}); it tries again in {ManagerSyncBackoff.Cap.TotalMinutes:0} minutes.");
                wait = ManagerSyncBackoff.Cap;
            }

            await WaitAsync(wait, stoppingToken);
        }
    }

    /// <summary>Runs one cycle once no other cycle is running.</summary>
    public async Task<ManagerSyncCycleResult> RunCycleAsync(bool reconcile, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            return await cycle.RunAsync(reconcile, cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>The next wait (null: until woken), recorded with the failure count in the state row while connected.</summary>
    private async Task<TimeSpan?> ScheduleAsync(ManagerSyncCycleResult result, CancellationToken cancellationToken)
    {
        var settings = await settingsStore.GetAsync(cancellationToken);
        var interval = TimeSpan.FromSeconds(Math.Clamp(settings.IntervalSeconds, ManagerSyncDefaults.MinIntervalSeconds, ManagerSyncDefaults.MaxIntervalSeconds));
        var state = await stateStore.GetAsync(cancellationToken);
        var failures = result.Outcome == ManagerSyncCycleOutcome.Failed ? state.BackoffLevel + 1 : 0;
        TimeSpan? wait = result.Outcome == ManagerSyncCycleOutcome.Stopped ? null : backoff.Delay(interval, failures);

        if (Scheduled(state))
        {
            var next = wait is { } w ? clock.UtcNow + w : (DateTime?)null;
            await stateStore.UpdateAsync(s =>
            {
                // A Disconnect, origin change or Connect during the cycle owns the row now; leave it alone.
                if (Scheduled(s))
                {
                    s.BackoffLevel = failures;
                    s.NextAttemptAt = next;
                }
            }, cancellationToken);
        }

        return wait;
    }

    private async Task WaitAsync(TimeSpan? wait, CancellationToken stoppingToken)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
        var woken = wakeup.WaitAsync(linked.Token);
        if (wait is { } timer)
        {
            await Task.WhenAny(woken, delay.DelayAsync(timer, linked.Token));
        }
        else
        {
            await Task.WhenAny(woken);
        }

        await linked.CancelAsync();
        stoppingToken.ThrowIfCancellationRequested();
    }

    private static bool Scheduled(ManagerSyncState state) =>
        state.ConnectionStatus is ManagerSyncConnectionStatus.Connected or ManagerSyncConnectionStatus.Error;
}
