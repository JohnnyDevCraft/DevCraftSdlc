using DevCraft.Core.Domain;

namespace DevCraft.Core.Api.Contracts;

/// <summary>
/// One entry of the Feature log index (WI-132 R2.2): metadata, a short preview and the URL that returns the full text.
/// <see cref="Iteration"/> is null when unknown. A Manager-origin preview is neutralized and wrapped in its own
/// untrusted markers.
/// </summary>
public sealed record LogIndexItem(
    Guid Id,
    long Sequence,
    DateTime? Timestamp,
    string Author,
    LogType Type,
    FeatureStatus Status,
    int? Iteration,
    string? Origin,
    int ContentLength,
    string Preview,
    string Url,
    bool Resolved,
    DateTime? ResolvedAt,
    string? ResolvedBy);
