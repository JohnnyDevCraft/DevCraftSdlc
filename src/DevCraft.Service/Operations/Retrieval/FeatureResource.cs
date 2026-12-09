namespace DevCraft.Service.Operations.Retrieval;

/// <summary>
/// One text resource a Feature references (WI-132 D6): a document, library item or large field, with the collection it
/// is listed in (null for a metadata field) and its served text.
/// </summary>
public sealed record FeatureResource(string Id, string Name, string Type, string? Collection, string Text, DateTime? Timestamp = null);
