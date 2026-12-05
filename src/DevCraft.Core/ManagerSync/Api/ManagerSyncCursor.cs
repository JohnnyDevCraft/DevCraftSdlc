using System.Text.Json.Serialization;

namespace DevCraft.Core.ManagerSync.Api;

/// <summary>One per-entity-type cursor from <c>sync/cursors</c>: the highest revision Manager has seen in that epoch.</summary>
public sealed record ManagerSyncCursor(
    [property: JsonPropertyName("entity_type")] string EntityType,
    [property: JsonPropertyName("source_epoch")] Guid? SourceEpoch,
    [property: JsonPropertyName("last_applied_revision")] long LastAppliedRevision,
    [property: JsonPropertyName("last_full_sync_at")] DateTimeOffset? LastFullSyncAt,
    [property: JsonPropertyName("last_incremental_sync_at")] DateTimeOffset? LastIncrementalSyncAt);
