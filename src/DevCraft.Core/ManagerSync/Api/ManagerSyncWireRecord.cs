using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace DevCraft.Core.ManagerSync.Api;

/// <summary>
/// One record envelope in a batch. <see cref="Data"/> is the allowlisted entity DTO already projected to JSON;
/// <see cref="DeletedAt"/> and <see cref="Data"/> are left out when null (a tombstone needs no data).
/// </summary>
public sealed record ManagerSyncWireRecord(
    [property: JsonPropertyName("source_id")] Guid SourceId,
    [property: JsonPropertyName("source_revision")] long SourceRevision,
    [property: JsonPropertyName("deleted")] bool Deleted,
    [property: JsonPropertyName("deleted_at")] DateTimeOffset? DeletedAt,
    [property: JsonPropertyName("data")] JsonObject? Data);
