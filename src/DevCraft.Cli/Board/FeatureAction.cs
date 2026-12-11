namespace DevCraft.Cli.Board;

/// <summary>The operator actions a Feature can offer, as the UI names them (feature-actions.service.ts).</summary>
public enum FeatureAction
{
    Run,
    Unblock,
    Complete,
    Return,
    MoveToApproval,
    MoveToComplete,
    Cancel,
    Release,

    /// <summary>Merge an Approval local-only Feature into its base branch (WI-143 R9, R10).</summary>
    MergeLocally,

    /// <summary>Open the Feature's copy in VS Code through the service (WI-143 R5.1).</summary>
    OpenInVsCode,

    /// <summary>Open a terminal at the Feature's copy through the service (WI-143 R5.1).</summary>
    OpenInTerminal,
}
