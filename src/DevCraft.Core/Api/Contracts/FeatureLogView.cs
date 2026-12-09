using DevCraft.Core.Domain;

namespace DevCraft.Core.Api.Contracts;

/// <summary>
/// One Feature log entry as the UI, CLI and agents read it. <see cref="Author"/> is the display name ("Manager (remote)"
/// for input queued on DevCraft Manager); <see cref="Origin"/> is <c>Manager</c> for that input and null for local input
/// (WI-128 R33, D9). <see cref="Iteration"/> and the resolution fields come last (WI-132 TASK-134): an entry is resolved
/// when <see cref="ResolvedAt"/> is set.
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
    string? Origin = null,
    int? Iteration = null,
    DateTime? ResolvedAt = null,
    string? ResolvedBy = null,
    string? ResolutionNote = null);
