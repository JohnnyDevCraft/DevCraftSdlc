namespace DevCraft.Core.FeatureReads;

/// <summary>A resource with its raw content, before it is measured, listed or chunked.</summary>
internal sealed record ContextResource(string Kind, string Id, string Name, string? Content);
