namespace DevCraft.Core.Api.Contracts;

/// <summary>
/// One terminal application the service can open on this platform, and how its window closes when a run ends
/// (<c>OnExit</c>, <c>ByHandle</c> or <c>Limited</c>; null from a pre-beta.13 service).
/// </summary>
public sealed record TerminalInfo(string Id, string Name, bool Available, string? Close = null);
