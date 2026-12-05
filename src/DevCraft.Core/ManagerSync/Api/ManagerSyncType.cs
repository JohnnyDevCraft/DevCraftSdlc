namespace DevCraft.Core.ManagerSync.Api;

/// <summary>Manager's <c>sync_type</c>. Full and Reconciliation behave the same on the server (Research T1).</summary>
public enum ManagerSyncType
{
    Full,
    Incremental,
    Reconciliation,
}
