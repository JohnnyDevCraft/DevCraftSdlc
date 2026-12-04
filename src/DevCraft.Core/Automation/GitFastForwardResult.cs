namespace DevCraft.Core.Automation;

/// <summary>
/// The structured result of <see cref="IGitInspector.FastForward"/>: the outcome, the branch it ran on and git's text.
/// </summary>
public sealed record GitFastForwardResult(GitFastForwardOutcome Outcome, string? Branch, string Output)
{
    public bool Succeeded => Outcome is GitFastForwardOutcome.Updated or GitFastForwardOutcome.UpToDate;
}
