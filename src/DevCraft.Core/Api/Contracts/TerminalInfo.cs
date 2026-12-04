namespace DevCraft.Core.Api.Contracts;

/// <summary>One terminal application the service can open on this platform.</summary>
public sealed record TerminalInfo(string Id, string Name, bool Available);
