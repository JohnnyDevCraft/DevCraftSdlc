using System.Text.Json.Serialization;

namespace DevCraft.Core.ManagerSync.Api;

/// <summary>
/// Manager's <c>SyncSessionResource</c>. Check <see cref="Status"/>, <see cref="SyncType"/> and <see cref="SourceEpoch"/>: a replayed create returns the stored session as it is.
/// The record counts are null when Manager answers a new session before reloading its database defaults (WI-129).
/// </summary>
public sealed record ManagerSyncSession(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("client_request_id")] Guid ClientRequestId,
    [property: JsonPropertyName("sync_type")] ManagerSyncType SyncType,
    [property: JsonPropertyName("status")] ManagerSyncSessionStatus Status,
    [property: JsonPropertyName("source_epoch")] Guid SourceEpoch,
    [property: JsonPropertyName("records_received")] int? RecordsReceived,
    [property: JsonPropertyName("records_created")] int? RecordsCreated,
    [property: JsonPropertyName("records_updated")] int? RecordsUpdated,
    [property: JsonPropertyName("records_deleted")] int? RecordsDeleted,
    [property: JsonPropertyName("started_at")] DateTimeOffset? StartedAt,
    [property: JsonPropertyName("completed_at")] DateTimeOffset? CompletedAt,
    [property: JsonPropertyName("error_message")] string? ErrorMessage);
