using System.Text.Json.Serialization;

namespace DevCraft.Core.ManagerSync.Api;

/// <summary>The batch answer (no <c>data</c> wrapper): the body <see cref="Status"/> decides success, not the HTTP status.</summary>
public sealed record ManagerSyncBatchResult(
    [property: JsonPropertyName("batch_number")] int BatchNumber,
    [property: JsonPropertyName("entity_type")] string EntityType,
    [property: JsonPropertyName("status")] ManagerSyncBatchStatus Status,
    [property: JsonPropertyName("record_count")] int RecordCount,
    [property: JsonPropertyName("session")] ManagerSyncSession Session)
{
    /// <summary>True only for body status Processed: Failed and Received batches are not applied, whatever the HTTP status.</summary>
    [JsonIgnore]
    public bool IsProcessed => Status == ManagerSyncBatchStatus.Processed;
}
