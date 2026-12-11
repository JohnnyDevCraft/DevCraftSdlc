namespace DevCraft.Core.Launching;

/// <summary><c>GET /api/editors</c>: the saved selection, the installs, and a message when none was found.</summary>
public sealed record EditorListing(string Selected, IReadOnlyList<EditorItem> Items, string? Message);
