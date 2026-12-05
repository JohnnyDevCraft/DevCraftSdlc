using System.Text.Json;
using System.Text.Json.Serialization;

namespace DevCraft.Core.ManagerSync.Api;

/// <summary>
/// Manager's <c>DirectiveResource</c>. <see cref="Type"/> and <see cref="Source"/> stay strings so an unknown type
/// from a newer Manager can be rejected by the executor instead of failing the whole poll. Parameters travel in
/// <see cref="Instructions"/> and <see cref="TargetStatus"/>; <see cref="Payload"/> is null in practice.
/// </summary>
public sealed record ManagerSyncDirective(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("source")] string? Source,
    [property: JsonPropertyName("status")] ManagerSyncDirectiveStatus Status,
    [property: JsonPropertyName("work_item_source_id")] Guid? WorkItemSourceId,
    [property: JsonPropertyName("feature_source_id")] Guid? FeatureSourceId,
    [property: JsonPropertyName("instructions")] string? Instructions,
    [property: JsonPropertyName("target_status")] string? TargetStatus,
    [property: JsonPropertyName("expected_status")] string? ExpectedStatus,
    [property: JsonPropertyName("expected_source_revision")] long? ExpectedSourceRevision,
    [property: JsonPropertyName("payload")] JsonElement? Payload,
    [property: JsonPropertyName("idempotency_key")] string? IdempotencyKey,
    [property: JsonPropertyName("available_at")] DateTimeOffset? AvailableAt,
    [property: JsonPropertyName("expires_at")] DateTimeOffset? ExpiresAt,
    [property: JsonPropertyName("acknowledged_at")] DateTimeOffset? AcknowledgedAt,
    [property: JsonPropertyName("completed_at")] DateTimeOffset? CompletedAt,
    [property: JsonPropertyName("last_error")] string? LastError,
    [property: JsonPropertyName("result")] JsonElement? Result,
    [property: JsonPropertyName("created_at")] DateTimeOffset? CreatedAt)
{
    /// <summary>Completed, Failed, Rejected, Canceled or Expired (Manager's <c>isTerminal</c>): nothing more may be done with it.</summary>
    [JsonIgnore]
    public bool IsTerminal => Status is ManagerSyncDirectiveStatus.Completed or ManagerSyncDirectiveStatus.Failed
        or ManagerSyncDirectiveStatus.Rejected or ManagerSyncDirectiveStatus.Canceled or ManagerSyncDirectiveStatus.Expired;
}
