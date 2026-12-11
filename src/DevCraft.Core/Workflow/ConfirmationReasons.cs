namespace DevCraft.Core.Workflow;

/// <summary>
/// Why a call needs the operator's confirmation, as data beside the warning sentence (WI-128 TASK-033), so a caller such
/// as the directive executor can tell a plain move from one that could lose work (R29b) without reading text.
/// </summary>
[Flags]
public enum ConfirmationReasons
{
    None = 0,

    /// <summary>The status change itself is being confirmed.</summary>
    MoveItself = 1,

    /// <summary>An agent is running or a run is requested; it will be stopped.</summary>
    StopsRun = 2,

    /// <summary>The Feature goes to Complete without passing Approval.</summary>
    SkipsApproval = 4,

    /// <summary>The Feature's pull request is not merged.</summary>
    PullRequestNotMerged = 8,

    /// <summary>The Feature has no pull request.</summary>
    PullRequestMissing = 16,

    /// <summary>A reason not listed above; the warning sentence describes it.</summary>
    Other = 32,

    /// <summary>Merge Locally's preview: the repository, branch, base, commit and method to confirm (WI-143 R10.2).</summary>
    MergeLocallyPreview = 64,

    /// <summary>A local-only Feature's branch is not merged into the base (WI-143 TASK-059).</summary>
    LocalBranchNotMerged = 128,
}
