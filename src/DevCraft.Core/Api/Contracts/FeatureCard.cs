using DevCraft.Core.Domain;

namespace DevCraft.Core.Api.Contracts;

/// <summary>A Feature as the board shows it, with the six badges and, when blocked, why it is not moving (WI-133 R5.7). Property order is the JSON order the UI reads; the local-only fields are appended (WI-143 R6, R9.2), then the automatic merge status (WI-145 R6).</summary>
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
    bool WaitingForSlot,
    BlockedReason? BlockedReason = null,
    bool LocalOnly = false,
    bool CanMergeLocally = false,
    string? MergeLocallyReason = null,
    LocalMergeStatus LocalMergeStatus = LocalMergeStatus.None,
    AutoMergeView? AutoMerge = null);
