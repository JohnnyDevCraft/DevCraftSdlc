namespace DevCraft.Core.Api.Contracts;

/// <summary>A library item as <c>/api/library/{kind}</c> returns it.</summary>
public sealed record LibraryItemView(Guid Id, string Name, string? Content, string? Slug = null, string? Source = null);
