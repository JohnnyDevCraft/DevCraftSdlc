using DevCraft.Core.ManagerSync.Api;

namespace DevCraft.Core.ManagerSync;

/// <summary>
/// One session to run: who calls, the epoch and type, the records to send, whether this cycle's heartbeat succeeded
/// (A11: only then does a 5xx count towards isolating a record) and whether the session must not complete as
/// <c>Completed</c> even if every batch is processed. <see cref="Coverage"/>, for Full and Reconciliation sessions, is asked
/// with the records this session processed whether a Completed session may declare <c>coverage_complete</c>.
/// </summary>
public sealed record ManagerSessionPlan(
    ManagerSyncCallContext Context,
    Guid Epoch,
    ManagerSyncType SyncType,
    IReadOnlyList<ManagerOutgoingRecord> Records,
    bool HeartbeatHealthy,
    bool ForcePartial = false,
    Func<IReadOnlySet<ManagerSyncRef>, CancellationToken, Task<bool?>>? Coverage = null);
