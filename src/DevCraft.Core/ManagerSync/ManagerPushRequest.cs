using DevCraft.Core.ManagerSync.Api;

namespace DevCraft.Core.ManagerSync;

/// <summary>One push in a cycle: the caller, the origin and epoch, the stored capabilities, the heartbeat result and whether Reconcile was asked for.</summary>
public sealed record ManagerPushRequest(
    ManagerSyncCallContext Context,
    string Origin,
    Guid Epoch,
    IReadOnlyList<string> Capabilities,
    bool HeartbeatHealthy,
    bool Reconcile = false);
