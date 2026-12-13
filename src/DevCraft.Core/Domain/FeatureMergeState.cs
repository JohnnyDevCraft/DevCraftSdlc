namespace DevCraft.Core.Domain;

/// <summary>
/// What DevCraft knows about one Feature's way to a merge (WI-145 R39): the last read of its pull request, when to read
/// again, the merge request it made and the evidence it merged on. One row per Feature, kept after completion.
/// </summary>
public class FeatureMergeState
{
    public Guid FeatureId { get; set; }
    public Feature Feature { get; set; } = null!;

    public AutoMergeStatus Status { get; set; }

    /// <summary>The code of the first reason; a Feature log entry is written only when it changes.</summary>
    public string? ReasonCode { get; set; }

    /// <summary>That reason's text as it was last decided, for readers that do not evaluate, such as the manifest.</summary>
    public string? ReasonText { get; set; }

    /// <summary>Whether that reason waits for a person; an announcement is made only when this becomes true (R44).</summary>
    public bool NeedsPerson { get; set; }

    /// <summary>The pull request head the last read saw.</summary>
    public string? HeadCommit { get; set; }

    /// <summary>When that head was first seen; a new head must stand for a minute before a merge (R14).</summary>
    public DateTime? HeadSeenAt { get; set; }

    /// <summary>The base branch tip the last read saw.</summary>
    public string? BaseCommit { get; set; }

    /// <summary>The last successful pull request read, as JSON.</summary>
    public string? Snapshot { get; set; }

    public DateTime? SnapshotAt { get; set; }

    /// <summary>Names of the passed checks of the read before, so a merge needs the same set on two reads (R14).</summary>
    public string? PreviousChecks { get; set; }

    public DateTime? NextPollAt { get; set; }

    /// <summary>Failed reads in a row; drives the backoff.</summary>
    public int FailureCount { get; set; }

    /// <summary>Why the last read failed; null after a good one.</summary>
    public string? PollError { get; set; }

    /// <summary>The head DevCraft asked GitHub to merge, saved before the request (R23).</summary>
    public string? ExpectedHead { get; set; }

    /// <summary>
    /// Failed reads of the base branch's rules in a row, why, and when to try again (Code Review finding 4). Apart from the
    /// pull request's own read failures, so a good read in between does not reset the backoff.
    /// </summary>
    public int RulesFailures { get; set; }

    public string? RulesError { get; set; }
    public DateTime? RulesRetryAt { get; set; }

    public DateTime? RequestedAt { get; set; }
    public MergeRequestOutcome? RequestOutcome { get; set; }
    public string? RequestError { get; set; }

    /// <summary>The reviewers this head needs, as a JSON array of id and name (R7).</summary>
    public string? RequiredReviewers { get; set; }

    /// <summary>What the Build &amp; Test run validated: the branch tip, the base tip and the merged tree (R35).</summary>
    public string? ValidatedHead { get; set; }

    public string? ValidatedBase { get; set; }
    public string? ValidatedTree { get; set; }
}
