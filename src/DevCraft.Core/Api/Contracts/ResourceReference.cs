namespace DevCraft.Core.Api.Contracts;

/// <summary>
/// A required retrieval reference (WI-132 R1.6): the stable ID, what the resource is, the relative URL that returns it
/// in full (in chunks when large), its length and revision. Follow <see cref="Url"/>; never build the path.
/// </summary>
public sealed record ResourceReference(
    string Id,
    string Name,
    string Type,
    bool Required,
    string Url,
    int ContentLength,
    string Revision,
    DateTime? Timestamp = null,
    string? Preview = null);
