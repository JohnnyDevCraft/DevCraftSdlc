using System.Text.Json.Serialization;

namespace DevCraft.Core.ManagerSync.Api;

/// <summary>The heartbeat answer (no <c>data</c> wrapper). <c>remote_directives_enabled</c> is not here; read the installation for it.</summary>
public sealed record ManagerSyncHeartbeatResult(
    [property: JsonPropertyName("status")] ManagerSyncInstallationStatus Status,
    [property: JsonPropertyName("pending_directives")] int PendingDirectives,
    [property: JsonPropertyName("server_time")] DateTimeOffset ServerTime);
