namespace DevCraft.Core.Api.Contracts;

/// <summary>What the manifest expects after the current stage (WI-140 R3.2); information only, never a promise.</summary>
public enum ManifestNextStepDisposition
{
    AutoContinue,
    AwaitingRun,
    AwaitingPullRequest,
    AwaitingApproval,
    NoAgent,
    Unknown,
}
