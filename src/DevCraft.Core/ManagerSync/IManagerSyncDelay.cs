namespace DevCraft.Core.ManagerSync;

/// <summary>The sync loop's wait between cycles (TASK-104); a fake replaces it in tests so no test sleeps.</summary>
public interface IManagerSyncDelay
{
    Task DelayAsync(TimeSpan delay, CancellationToken cancellationToken);
}
