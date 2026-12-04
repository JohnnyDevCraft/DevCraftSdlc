using DevCraft.Core.Domain;

namespace DevCraft.Core.Api.Contracts;

public sealed record FeatureLogView(
    Guid Id,
    LogType Type,
    FeatureStatus Status,
    string? Content,
    DateTime? LogDate,
    string? AgentProcessId,
    string Author,
    Guid? AgentId,
    Guid? ReviewAgentId);
