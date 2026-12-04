namespace DevCraft.Core.Api.Contracts;

/// <summary><c>GET /api/health</c>, the only call that needs no token.</summary>
public sealed record HealthResponse(string? Status, string? Version, string? DataFolder, string? AppConfig);
