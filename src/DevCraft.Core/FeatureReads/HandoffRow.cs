using DevCraft.Core.Domain;

namespace DevCraft.Core.FeatureReads;

/// <summary>Log metadata the handoff decides on; the content is never loaded for it.</summary>
internal sealed record HandoffRow(
    Guid Id,
    LogType Type,
    FeatureStatus Status,
    DateTime? LogDate,
    string? AgentProcessId,
    Guid? AgentId,
    Guid? ReviewAgentId,
    string? Origin,
    string? AgentName,
    string? ReviewAgentName);
