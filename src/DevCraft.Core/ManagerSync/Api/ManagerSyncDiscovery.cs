using System.Text.Json.Serialization;

namespace DevCraft.Core.ManagerSync.Api;

/// <summary>Manager's desktop client discovery document (<c>GET /api/v1/oauth/desktop-client</c>, WI-129 item 8). Validation is the caller's job.</summary>
public sealed record ManagerSyncDiscovery(
    [property: JsonPropertyName("client_id")] string ClientId,
    [property: JsonPropertyName("authorize_url")] string AuthorizeUrl,
    [property: JsonPropertyName("token_url")] string TokenUrl,
    [property: JsonPropertyName("redirect_uri")] string RedirectUri,
    [property: JsonPropertyName("scopes")] IReadOnlyList<string> Scopes,
    [property: JsonPropertyName("pkce")] string Pkce,
    [property: JsonPropertyName("protocol_version")] string ProtocolVersion,
    [property: JsonPropertyName("capabilities")] IReadOnlyList<string> Capabilities);
