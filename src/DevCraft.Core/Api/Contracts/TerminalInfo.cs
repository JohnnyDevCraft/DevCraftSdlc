namespace DevCraft.Core.Api.Contracts;

/// <summary>
/// One terminal application the service can open on this platform, and how its window closes when a run ends
/// (<c>OnExit</c>, <c>ByHandle</c> or <c>Limited</c>; null from a pre-beta.13 service), and whether Open in Terminal can
/// use it (null from a pre-rc.1 service) with the reason when it cannot (WI-143 R1.3).
/// </summary>
public sealed record TerminalInfo(string Id, string Name, bool Available, string? Close = null, bool? FolderSupported = null, string? Message = null);
