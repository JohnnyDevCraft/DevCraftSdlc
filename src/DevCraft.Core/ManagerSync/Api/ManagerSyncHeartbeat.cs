using System.Text.Json.Serialization;

namespace DevCraft.Core.ManagerSync.Api;

/// <summary>The <c>installations/heartbeat</c> body. Nulls are omitted; Manager ignores missing fields here.</summary>
public sealed record ManagerSyncHeartbeat(
    [property: JsonPropertyName("sync_interval_seconds")] int SyncIntervalSeconds,
    [property: JsonPropertyName("active_work_count")] int? ActiveWorkCount = null,
    [property: JsonPropertyName("active_agent_count")] int? ActiveAgentCount = null,
    [property: JsonPropertyName("devcraft_version")] string? DevCraftVersion = null,
    [property: JsonPropertyName("service_version")] string? ServiceVersion = null,
    [property: JsonPropertyName("source_schema_version")] int? SourceSchemaVersion = null,
    [property: JsonPropertyName("protocol_version")] string? ProtocolVersion = null);
