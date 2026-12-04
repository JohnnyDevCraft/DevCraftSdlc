namespace DevCraft.Core.Api.Contracts;

/// <summary><c>GET /api/terminals</c>: discovered on every call, so calling it again is the rescan.</summary>
public sealed record TerminalsResponse(string Platform, string? Default, string Selected, List<TerminalInfo> Terminals);
