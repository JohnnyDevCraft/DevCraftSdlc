using DevCraft.Core.Domain;

namespace DevCraft.Core.Api.Contracts;

/// <summary>A Feature as the board shows it, with the six badges. Property order is the JSON order the UI reads.</summary>
public sealed record FeatureCard(
    Guid Id,
    string Name,
    FeatureStatus Status,
    string? Branch,
    bool IsActive,
    bool RunRequested,
    string? PullRequestUrl,
    DateTime? StatusChangedAt,
    DateTime? StartDate,
    DateTime? CompleteDate,
    CardProject Project,
    CardWorkItem WorkItem,
    string? WorkingCopy,
    string? RepoGroup,
    bool WaitingForOperator,
    bool WaitingForCopy,
    bool NoAgent,
    bool WaitingForSlot);
