namespace DevCraft.Core.ManagerSync.Api;

/// <summary>Manager's <c>SyncSessionStatus</c>. Only Completed, Partial and Failed may be sent on complete.</summary>
public enum ManagerSyncSessionStatus
{
    Started,
    Processing,
    Completed,
    Partial,
    Failed,
}
