using DevCraft.Core.Domain.ManagerSync;

namespace DevCraft.Core.Api.Contracts;

/// <summary>
/// A local record the sync does not send, and why (R22, R25a). <see cref="DisplayName"/> (JSON <c>displayName</c>) is the
/// record's name as the operator knows it, for example the project name or a repo's folder; null when the record has none.
/// </summary>
public sealed record ManagerHeldRecordView(ManagerSyncEntityType EntityType, Guid SourceId, string Reason, string? DisplayName = null);
