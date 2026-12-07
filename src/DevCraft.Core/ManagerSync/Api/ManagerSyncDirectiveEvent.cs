using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace DevCraft.Core.ManagerSync.Api;

/// <summary>
/// The directive <c>events</c> body. <see cref="SourceEventId"/> is required here (Manager allows null but then never
/// deduplicates), so a retried report changes nothing on the server.
/// </summary>
public sealed record ManagerSyncDirectiveEvent(
    [property: JsonPropertyName("source_event_id")] Guid SourceEventId,
    [property: JsonPropertyName("new_status")] ManagerSyncDirectiveStatus NewStatus,
    [property: JsonPropertyName("occurred_at")] DateTimeOffset OccurredAt,
    [property: JsonPropertyName("message")] string? Message = null,
    [property: JsonPropertyName("result")] JsonObject? Result = null);
