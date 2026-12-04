namespace DevCraft.Core.Api.Contracts;

/// <summary>One row of <c>GET /api/library/{kind}</c> as <c>devcraft list</c> prints it (content is not shown).</summary>
public sealed record LibraryListItem(Guid Id, string Name, string? Slug, string? Source);
