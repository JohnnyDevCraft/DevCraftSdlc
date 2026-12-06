using DevCraft.Core.ManagerSync;

namespace DevCraft.Core.Tests.ManagerSync;

/// <summary>Records every wait the sync loop asks for and only ends one when the test calls <see cref="Elapse"/>.</summary>
internal sealed class FakeManagerSyncDelay : IManagerSyncDelay
{
    private readonly Lock _lock = new();
    private readonly List<TimeSpan> _requested = [];
    private TaskCompletionSource? _pending;

    public IReadOnlyList<TimeSpan> Requested
    {
        get
        {
            lock (_lock)
            {
                return [.. _requested];
            }
        }
    }

    public Task DelayAsync(TimeSpan delay, CancellationToken cancellationToken)
    {
        var pending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_lock)
        {
            _requested.Add(delay);
            _pending = pending;
        }

        cancellationToken.Register(() => pending.TrySetCanceled(cancellationToken));
        return pending.Task;
    }

    /// <summary>Ends the wait in progress, as if its time had passed.</summary>
    public void Elapse()
    {
        lock (_lock)
        {
            _pending?.TrySetResult();
            _pending = null;
        }
    }

    /// <summary>The <paramref name="count"/>th wait asked for, once the loop has asked for it.</summary>
    public async Task<TimeSpan> WaitForAsync(int count)
    {
        await ManagerSyncEventually.TrueAsync(() => Requested.Count >= count, $"the loop never asked for wait {count}");
        return Requested[count - 1];
    }
}
