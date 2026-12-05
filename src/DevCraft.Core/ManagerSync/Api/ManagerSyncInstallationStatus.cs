namespace DevCraft.Core.ManagerSync.Api;

/// <summary>Manager's <c>InstallationStatus</c> as returned by the installation resource and the heartbeat.</summary>
public enum ManagerSyncInstallationStatus
{
    Online,
    Stale,
    Offline,
    Disabled,
    Disconnected,
}
