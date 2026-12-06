using DevCraft.Core.Domain.ManagerSync;
using DevCraft.Core.ManagerSync.Api;

namespace DevCraft.Core.ManagerSync;

/// <summary>
/// What one session did. <see cref="CompletedAs"/> is the status sent on complete (null when no session could be opened).
/// <see cref="Error"/> is the failure that stopped it, if any; holds alone are not an error. <see cref="EpochConflictTypes"/>
/// are the types Manager answered with a 409 epoch conflict. <see cref="FailedEntityTypes"/> got a 5xx this cycle (A11).
/// </summary>
public sealed record ManagerSessionOutcome(
    Guid? SessionId,
    ManagerSyncSessionStatus? CompletedAs,
    int Processed,
    int Held,
    ManagerSyncError? Error,
    IReadOnlyList<ManagerSyncEntityType> EpochConflictTypes,
    IReadOnlyList<ManagerSyncEntityType> FailedEntityTypes);
