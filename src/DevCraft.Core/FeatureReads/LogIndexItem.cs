using DevCraft.Core.Domain;

namespace DevCraft.Core.FeatureReads;

/// <summary>
/// One entry in a log index page (WI-8 R2.2): metadata, the served text's length and a preview, never the full content.
/// <see cref="Untrusted"/> is true for Manager-origin entries.
/// </summary>
public sealed record LogIndexItem(
    Guid Id,
    DateTime? LogDate,
    LogType Type,
    FeatureStatus Status,
    string Author,
    Guid? AgentId,
    Guid? ReviewAgentId,
    string? AgentProcessId,
    string? Origin,
    int ContentLength,
    string Preview,
    bool Untrusted,
    string Path);
