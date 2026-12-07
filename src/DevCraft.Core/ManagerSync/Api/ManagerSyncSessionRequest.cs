using System.Text.Json.Serialization;

namespace DevCraft.Core.ManagerSync.Api;

/// <summary>The <c>sync/sessions</c> body. Manager is idempotent on <see cref="ClientRequestId"/> and may return an existing, even finished, session.</summary>
public sealed record ManagerSyncSessionRequest(
    [property: JsonPropertyName("client_request_id")] Guid ClientRequestId,
    [property: JsonPropertyName("sync_type")] ManagerSyncType SyncType,
    [property: JsonPropertyName("source_epoch")] Guid SourceEpoch);
