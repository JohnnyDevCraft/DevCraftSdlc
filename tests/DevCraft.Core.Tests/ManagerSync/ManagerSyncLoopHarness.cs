using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Domain.ManagerSync;
using DevCraft.Core.ManagerSync;
using DevCraft.Core.ManagerSync.Connection;
using DevCraft.Core.Tests.ManagerSync.Connection;

namespace DevCraft.Core.Tests.ManagerSync;

/// <summary>
/// A <see cref="ManagerSyncLoop"/> over a disposable database with a fake delay and either a scripted cycle or a real
/// <see cref="ManagerSyncCycleHarness"/> cycle. <see cref="Start"/> runs it in the background; dispose stops it.
/// </summary>
internal sealed class ManagerSyncLoopHarness : IAsyncDisposable
{
    private readonly CancellationTokenSource _stopping = new();
    private Task? _running;

    public ManagerSyncLoopHarness(ManagerSyncDb db, IManagerSyncCycle cycle, ManagerSyncWakeup? wakeup = null, Func<double>? jitter = null)
    {
        Db = db;
        Cycle = cycle;
        Wakeup = wakeup ?? new ManagerSyncWakeup();
        Settings = new ManagerSyncSettingsStore(db, new ManagerOriginChange(new RecordingSecretStore(), db.Clock), db.Clock);
        States = new ManagerSyncStateStore(db, db.Clock);
        Loop = new ManagerSyncLoop(cycle, Settings, States, Wakeup, Delay, new ManagerSyncBackoff(jitter ?? (() => 0)), Log, db.Clock);
    }

    public ManagerSyncDb Db { get; }

    public IManagerSyncCycle Cycle { get; }

    public ManagerSyncWakeup Wakeup { get; }

    public FakeManagerSyncDelay Delay { get; } = new();

    public ManagerSyncCapturingLog Log { get; } = new();

    public ManagerSyncSettingsStore Settings { get; }

    public ManagerSyncStateStore States { get; }

    public ManagerSyncLoop Loop { get; }

    public void Start() => _running = Task.Run(() => Loop.RunAsync(_stopping.Token));

    public Task SetIntervalAsync(int seconds) => Settings.UpdateAsync(new ManagerSettingsRequest(IntervalSeconds: seconds));

    /// <summary>A connected state on the default origin, as Connect leaves it.</summary>
    public Task ConnectAsync() => States.UpdateAsync(s =>
    {
        s.Origin = ManagerSyncDefaults.DefaultOrigin;
        s.ConnectionStatus = ManagerSyncConnectionStatus.Connected;
    });

    public async ValueTask DisposeAsync()
    {
        await _stopping.CancelAsync();
        if (_running is not null)
        {
            try
            {
                await _running;
            }
            catch (OperationCanceledException)
            {
            }
        }

        _stopping.Dispose();
    }
}
