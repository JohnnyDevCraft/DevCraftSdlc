namespace DevCraft.Core.Api.Contracts;

/// <summary>
/// <c>GET /api/announce/status</c> (WI-140 R9.2): the setting, the backend and its availability. <c>Verified</c> means the
/// last playback finished without error, never that it was heard.
/// </summary>
public sealed record AnnounceStatusResponse(
    bool Enabled,
    string Backend,
    string Availability,
    string? Reason,
    string? Guidance,
    string? LastResult,
    string? LastError);
