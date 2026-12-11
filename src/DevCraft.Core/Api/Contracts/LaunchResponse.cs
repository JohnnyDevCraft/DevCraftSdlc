namespace DevCraft.Core.Api.Contracts;

/// <summary>Answer of a successful <c>POST /api/launch</c>: what was opened.</summary>
public sealed record LaunchResponse(bool Launched, string Message);
