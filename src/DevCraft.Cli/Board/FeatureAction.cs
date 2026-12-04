namespace DevCraft.Cli.Board;

/// <summary>The operator actions a feature card can offer, as the UI names them (feature-actions.service.ts).</summary>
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
}
