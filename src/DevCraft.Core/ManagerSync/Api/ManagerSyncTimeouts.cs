namespace DevCraft.Core.ManagerSync.Api;

/// <summary>Per-call time limits: token calls may wait on a slow OAuth server, everything else gives up sooner (TASK-062).</summary>
public sealed record ManagerSyncTimeouts(TimeSpan Api, TimeSpan Token)
{
    public static readonly ManagerSyncTimeouts Default = new(TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(60));
}
