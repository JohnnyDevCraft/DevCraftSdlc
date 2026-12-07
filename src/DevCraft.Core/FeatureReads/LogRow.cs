using DevCraft.Core.Domain;

namespace DevCraft.Core.FeatureReads;

/// <summary>The columns a bounded read loads for one log row, with the agent names the legacy log view shows.</summary>
public sealed record LogRow(
    Guid Id,
    LogType Type,
    FeatureStatus Status,
    string? Content,
    DateTime? LogDate,
    string? AgentProcessId,
    Guid? AgentId,
    Guid? ReviewAgentId,
    string? Origin,
    string? AgentName,
    string? ReviewAgentName)
{
    public CursorPosition Position => new(LogDate, Id);
}
