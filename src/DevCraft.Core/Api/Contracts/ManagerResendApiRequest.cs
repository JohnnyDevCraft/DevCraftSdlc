using DevCraft.Core.Domain.ManagerSync;

namespace DevCraft.Core.Api.Contracts;

/// <summary>
/// Body of <c>POST /api/manager/resend</c> (WI-151 TASK-057): the records, a Project, an entity type, or any union of them.
/// At least one is needed.
/// </summary>
public sealed record ManagerResendApiRequest(
    IReadOnlyList<ManagerSyncRecordRefView>? Records = null,
    Guid? ProjectId = null,
    ManagerSyncEntityType? EntityType = null);
