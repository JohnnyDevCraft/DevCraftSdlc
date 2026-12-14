using DevCraft.Core.Domain.ManagerSync;

namespace DevCraft.Core.Api.Contracts;

/// <summary>
/// One held record in <c>GET /api/manager/held</c> (WI-151 TASK-102, R19, R20): what it is, the Project it belongs to (null
/// for Repo Groups, Work Items and records gone here), why it is held (redacted), the kind of hold and its retry state. The
/// name follows the held-list rules: logs are named by type and date, never by content.
/// </summary>
public sealed record ManagerHeldItemView(
    ManagerSyncEntityType EntityType,
    Guid SourceId,
    string? DisplayName,
    Guid? ProjectId,
    string? ProjectName,
    string Reason,
    ManagerHoldKind HoldKind,
    int HoldAttempts,
    DateTime? NextAttemptAt);
