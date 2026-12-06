using DevCraft.Core.Domain.ManagerSync;

namespace DevCraft.Core.Api.Contracts;

/// <summary>A local record the sync does not send, and why (R22, R25a).</summary>
public sealed record ManagerHeldRecordView(ManagerSyncEntityType EntityType, Guid SourceId, string Reason);
