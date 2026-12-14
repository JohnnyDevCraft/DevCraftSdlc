using DevCraft.Core.Domain.ManagerSync;

namespace DevCraft.Core.ManagerSync;

/// <summary>
/// Which acknowledged records to send again (WI-151 TASK-055): the given records, every record of a Project, every record
/// of an entity type, or the union of those given. At least one must be set.
/// </summary>
public sealed record ManagerResendRequest(
    IReadOnlyList<ManagerSyncRef>? Records = null,
    Guid? ProjectId = null,
    ManagerSyncEntityType? EntityType = null);
