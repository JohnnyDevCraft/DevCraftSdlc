using DevCraft.Core.Domain;

namespace DevCraft.Core.FeatureReads;

/// <summary>
/// One log entry, whole or as a chunk (WI-8 R3): its metadata, then the served text from <see cref="Offset"/>. Read on
/// from <see cref="NextOffset"/> while <see cref="HasMore"/> is true. Every chunk of a Manager-origin entry carries
/// <see cref="Untrusted"/>, also the middle ones that show no delimiter.
/// </summary>
public sealed record LogEntryRead(
    Guid Id,
    DateTime? LogDate,
    LogType Type,
    FeatureStatus Status,
    string Author,
    Guid? AgentId,
    Guid? ReviewAgentId,
    string? AgentProcessId,
    string? Origin,
    bool Untrusted,
    int Offset,
    int Length,
    int TotalLength,
    int NextOffset,
    bool HasMore,
    string Content);
