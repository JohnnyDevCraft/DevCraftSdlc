using DevCraft.Core.Domain;

namespace DevCraft.Core.Api.Contracts;

/// <summary>
/// One Feature log entry as the UI, CLI and agents read it. <see cref="Author"/> is the display name ("Manager (remote)"
/// for input queued on DevCraft Manager); <see cref="Origin"/> is <c>Manager</c> for that input and null for local input
/// (WI-128 R33, D9).
/// </summary>
public sealed record FeatureLogView(
    Guid Id,
    LogType Type,
    FeatureStatus Status,
    string? Content,
    DateTime? LogDate,
    string? AgentProcessId,
    string Author,
    Guid? AgentId,
    Guid? ReviewAgentId,
    string? Origin = null);
