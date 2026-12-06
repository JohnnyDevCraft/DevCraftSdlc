using System.Text.Json.Serialization;

namespace DevCraft.Core.ManagerSync.Api;

/// <summary>
/// Manager's <c>InstallationResource</c> (register and <c>installations/current</c>). It carries no account information.
/// The two flags are null when Manager answers register for a new installation before reloading its database defaults
/// (WI-129); only an explicit <c>true</c> counts as enabled.
/// </summary>
public sealed record ManagerSyncInstallation(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("installation_key")] Guid InstallationKey,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("hostname")] string Hostname,
    [property: JsonPropertyName("description")] string? Description,
    [property: JsonPropertyName("operating_system")] string? OperatingSystem,
    [property: JsonPropertyName("devcraft_version")] string? DevCraftVersion,
    [property: JsonPropertyName("service_version")] string? ServiceVersion,
    [property: JsonPropertyName("source_schema_version")] int? SourceSchemaVersion,
    [property: JsonPropertyName("protocol_version")] string? ProtocolVersion,
    [property: JsonPropertyName("sync_interval_seconds")] int SyncIntervalSeconds,
    [property: JsonPropertyName("status")] ManagerSyncInstallationStatus Status,
    [property: JsonPropertyName("is_enabled")] bool? IsEnabled,
    [property: JsonPropertyName("remote_directives_enabled")] bool? RemoteDirectivesEnabled,
    [property: JsonPropertyName("registered_at")] DateTimeOffset? RegisteredAt,
    [property: JsonPropertyName("last_heartbeat_at")] DateTimeOffset? LastHeartbeatAt,
    [property: JsonPropertyName("last_successful_sync_at")] DateTimeOffset? LastSuccessfulSyncAt);
