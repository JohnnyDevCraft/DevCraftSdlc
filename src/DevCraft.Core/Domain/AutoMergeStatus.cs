namespace DevCraft.Core.Domain;

/// <summary>Where a Feature in Approval is on its way to a merge (WI-145 R39), as both clients show it.</summary>
public enum AutoMergeStatus
{
    /// <summary>Nothing was evaluated yet, or the Feature is not in Approval.</summary>
    None,
    WaitingForReviewers,
    ReviewBlocked,
    WaitingForChecks,
    ChecksFailed,
    WaitingForBranchUpdate,
    Validating,
    ValidationFailed,
    HumanMergeRequired,
    Held,
    Ready,
    Merging,
    Queued,
    Merged,
}
