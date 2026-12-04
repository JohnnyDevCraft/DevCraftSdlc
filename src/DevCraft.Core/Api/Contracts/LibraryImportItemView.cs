namespace DevCraft.Core.Api.Contracts;

/// <summary>What a library import did with one item; <see cref="Outcome"/> is Added, Updated, Unchanged, LocallyModified or Failed.</summary>
public sealed record LibraryImportItemView(string Kind, string Name, string? Slug, string Outcome, string? Reason = null);
