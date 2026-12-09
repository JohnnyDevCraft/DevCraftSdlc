namespace DevCraft.Core.Api.Contracts;

/// <summary>A later page of a manifest collection; bound to the manifest revision it continues (WI-132 R1.7, A11).</summary>
public sealed record ManifestCollectionPage(
    string Name,
    string ManifestRevision,
    int Total,
    int Remaining,
    string? Next,
    IReadOnlyList<ResourceReference> Items);
