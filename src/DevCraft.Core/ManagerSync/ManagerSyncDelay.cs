namespace DevCraft.Core.ManagerSync;

/// <summary>The real wait: <see cref="Task.Delay(TimeSpan, CancellationToken)"/>.</summary>
public sealed class ManagerSyncDelay : IManagerSyncDelay
{
    public Task DelayAsync(TimeSpan delay, CancellationToken cancellationToken) => Task.Delay(delay, cancellationToken);
}
