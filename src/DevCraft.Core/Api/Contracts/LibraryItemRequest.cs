namespace DevCraft.Core.Api.Contracts;

/// <summary>The body of a library create or edit: name and content only, as in the UI.</summary>
public sealed record LibraryItemRequest(string Name, string Content);
