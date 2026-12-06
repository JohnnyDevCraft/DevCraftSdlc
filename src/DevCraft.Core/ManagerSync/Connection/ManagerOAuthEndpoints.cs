namespace DevCraft.Core.ManagerSync.Connection;

/// <summary>
/// The validated OAuth client of one Manager origin: from its discovery document (<see cref="Discovered"/>) or from an
/// operator-entered client ID with Passport's default routes and no capabilities (A13).
/// </summary>
public sealed record ManagerOAuthEndpoints(
    string ClientId,
    Uri AuthorizeUrl,
    Uri TokenUrl,
    IReadOnlyList<string> Capabilities,
    string? ProtocolVersion,
    bool Discovered);
