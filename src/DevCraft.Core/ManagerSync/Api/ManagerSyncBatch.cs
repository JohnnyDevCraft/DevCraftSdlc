namespace DevCraft.Core.ManagerSync.Api;

/// <summary>
/// One batch for one entity type. The client sends <c>payload_hash</c> as the lowercase SHA-256 of the serialized
/// <c>records</c> array, so the same records always give the same hash (Manager compares it only for idempotency).
/// </summary>
public sealed record ManagerSyncBatch(string EntityType, IReadOnlyList<ManagerSyncWireRecord> Records);
