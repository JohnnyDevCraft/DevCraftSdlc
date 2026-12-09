namespace DevCraft.Core.Api.Contracts;

/// <summary>
/// One resource collection of the manifest (WI-132 R1.5, R1.7): the first page of references, how many remain, and the
/// URL of the next page. Every item of a required collection must be retrieved; follow <see cref="Next"/> to the end.
/// </summary>
public sealed record ManifestCollection(
    string Name,
    bool Required,
    int Total,
    int Remaining,
    string? Next,
    IReadOnlyList<ResourceReference> Items);
