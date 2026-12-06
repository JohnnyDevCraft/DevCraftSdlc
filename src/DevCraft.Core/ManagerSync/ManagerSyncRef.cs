using DevCraft.Core.Domain.ManagerSync;

namespace DevCraft.Core.ManagerSync;

/// <summary>One synced record, by entity type and local id.</summary>
public readonly record struct ManagerSyncRef(ManagerSyncEntityType EntityType, Guid SourceId);
