using DevCraft.Core.Domain;

namespace DevCraft.Core.Api.Contracts;

/// <summary>
/// One Feature row on the Work Item detail. The run fields (appended in rc.1, WI-143 D13) come from the same rule as the
/// board card so the row menu offers the same actions; the local-only fields are filled by the Merge Locally rules.
/// </summary>
public sealed record WorkItemFeature(
    Guid Id,
    string Name,
    FeatureStatus Status,
    string? Branch,
    string? PullRequestUrl,
    string Project,
    string? RepoGroup,
    string? WorkingCopy,
    bool Running,
    bool IsActive = false,
    bool WaitingForOperator = false,
    bool RunRequested = false,
    bool LocalOnly = false,
    bool CanMergeLocally = false,
    string? MergeLocallyReason = null,
    LocalMergeStatus LocalMergeStatus = LocalMergeStatus.None);
