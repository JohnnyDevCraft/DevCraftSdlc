using DevCraft.Core.Domain;

namespace DevCraft.Core.Api.Contracts;

/// <summary>The metadata of a log entry served as a chunk: who wrote it, when, and its resolution state.</summary>
public sealed record ResourceChunkMetadata(
    DateTime? Timestamp,
    string Author,
    LogType Type,
    FeatureStatus Status,
    int? Iteration,
    long Sequence,
    bool Resolved,
    DateTime? ResolvedAt,
    string? ResolvedBy,
    string? ResolutionNote);
