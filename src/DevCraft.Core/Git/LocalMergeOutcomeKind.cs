namespace DevCraft.Core.Git;

/// <summary>How a Merge Locally or Recheck call ended (WI-143 R10).</summary>
public enum LocalMergeOutcomeKind
{
    /// <summary>Unconfirmed: what would be merged; nothing changed.</summary>
    Preview,

    /// <summary>A check failed before anything was changed.</summary>
    Refused,

    /// <summary>DevCraft made the merge commit and completed the Feature.</summary>
    Merged,

    /// <summary>The reviewed commit is already on the base, merged by hand; the operator may Complete.</summary>
    MergedManually,

    /// <summary>The merge started and did not finish; the repository is left as Git left it.</summary>
    Failed,

    NotFound,
}
