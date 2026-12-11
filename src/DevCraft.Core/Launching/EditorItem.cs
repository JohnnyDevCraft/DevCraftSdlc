namespace DevCraft.Core.Launching;

/// <summary>One row of <c>GET /api/editors</c> (WI-143 R1.7): a detected install, or a saved one no longer found.</summary>
public sealed record EditorItem(string Id, string Name, string Path, bool Available, bool Supported, string? Message);
