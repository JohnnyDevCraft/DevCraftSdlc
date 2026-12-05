namespace DevCraft.Core.ManagerSync.Api;

/// <summary>Manager's <c>DirectiveStatus</c>. Acknowledge can return <see cref="Expired"/> or an already terminal status.</summary>
public enum ManagerSyncDirectiveStatus
{
    Pending,
    Acknowledged,
    InProgress,
    Completed,
    Failed,
    Rejected,
    Canceled,
    Expired,
}
