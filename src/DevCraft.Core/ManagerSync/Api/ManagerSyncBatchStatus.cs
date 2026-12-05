namespace DevCraft.Core.ManagerSync.Api;

/// <summary>Manager's <c>SyncBatchStatus</c>. Only <see cref="Processed"/> is success; a re-sent batch comes back with HTTP 200 whatever its status.</summary>
public enum ManagerSyncBatchStatus
{
    Received,
    Processed,
    Failed,
}
