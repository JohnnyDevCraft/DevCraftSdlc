using DevCraft.Core.ManagerSync.Api;

namespace DevCraft.Core.ManagerSync;

/// <summary>
/// What a push did. <see cref="Error"/> is a failure that calls for backoff. <see cref="Reason"/> is a standing condition to
/// show in status (for example <see cref="ManagerSyncMessages.FullSyncNeeded"/>); it is not a failure.
/// </summary>
public sealed record ManagerPushOutcome(
    IReadOnlyList<ManagerSessionOutcome> Sessions,
    ManagerSyncError? Error,
    string? Reason,
    bool ReconcileRefused)
{
    public int Processed => Sessions.Sum(s => s.Processed);

    public int Held => Sessions.Sum(s => s.Held);
}
