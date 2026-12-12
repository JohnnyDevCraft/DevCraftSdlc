namespace DevCraft.Core.Automation;

/// <summary>What a poll step did: whether a pass should follow, and when the next pull request is due.</summary>
public sealed record PullRequestStepReport(bool Changed, TimeSpan? NextIn)
{
    public static readonly PullRequestStepReport Nothing = new(false, null);
}
