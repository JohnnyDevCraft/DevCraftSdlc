using System.Text.Json.Serialization;

namespace DevCraft.Core.ManagerSync.Api;

/// <summary>
/// The <c>installations/register</c> body. <see cref="SyncIntervalSeconds"/> is required here because Manager resets an
/// omitted interval to 60 on every re-register (Research T1).
/// </summary>
public sealed record ManagerSyncRegistration(
    [property: JsonPropertyName("installation_key")] Guid InstallationKey,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("hostname")] string Hostname,
    [property: JsonPropertyName("sync_interval_seconds")] int SyncIntervalSeconds,
    [property: JsonPropertyName("description")] string? Description = null,
    [property: JsonPropertyName("operating_system")] string? OperatingSystem = null,
    [property: JsonPropertyName("devcraft_version")] string? DevCraftVersion = null,
    [property: JsonPropertyName("service_version")] string? ServiceVersion = null,
    [property: JsonPropertyName("source_schema_version")] int? SourceSchemaVersion = null,
    [property: JsonPropertyName("protocol_version")] string? ProtocolVersion = null);
