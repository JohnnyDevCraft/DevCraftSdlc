using DevCraft.Core.Domain.ManagerSync;

namespace DevCraft.Core.Api.Contracts;

/// <summary>One synced record by entity type and source ID (WI-151).</summary>
public sealed record ManagerSyncRecordRefView(ManagerSyncEntityType EntityType, Guid SourceId);
