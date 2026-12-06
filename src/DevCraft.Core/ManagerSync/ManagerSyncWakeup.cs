using System.Threading.Channels;

namespace DevCraft.Core.ManagerSync;

/// <summary>
/// Wakes the sync loop early (TASK-104): Sync Now, a settings change and a finished Connect. Signals coalesce, so any number
/// of wakes during a running cycle cause one more cycle after it, never a second one beside it. A Reconcile request rides
/// on the next cycle (TASK-105).
/// </summary>
public sealed class ManagerSyncWakeup
{
    private readonly Channel<bool> _signals = Channel.CreateBounded<bool>(new BoundedChannelOptions(1)
    {
        FullMode = BoundedChannelFullMode.DropWrite,
        SingleReader = true,
    });

    private int _reconcile;

    public void Wake() => _signals.Writer.TryWrite(true);

    /// <summary>Asks the next cycle for a Reconciliation session and wakes the loop.</summary>
    public void RequestReconcile()
    {
        Interlocked.Exchange(ref _reconcile, 1);
        Wake();
    }

    /// <summary>Whether a Reconcile was requested since the last call; clears the request.</summary>
    public bool TakeReconcile() => Interlocked.Exchange(ref _reconcile, 0) == 1;

    /// <summary>Completes on the next wake; a wake that came while nobody waited completes it at once.</summary>
    public async Task WaitAsync(CancellationToken cancellationToken) => await _signals.Reader.ReadAsync(cancellationToken);
}
