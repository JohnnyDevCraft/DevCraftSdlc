namespace DevCraft.Core.Workflow.AutoMerge;

/// <summary>What one required reviewer said about the current head (WI-145 R11). Only <see cref="Approved"/> counts.</summary>
public enum ReviewerResult
{
    /// <summary>No run at this head yet, including when only an older head was reviewed.</summary>
    NotStarted,
    Running,

    /// <summary>The run completed without a verdict for this head.</summary>
    NoVerdict,

    /// <summary>The run failed, timed out, was canceled or was released.</summary>
    Failed,
    Blocking,
    Approved,
}
