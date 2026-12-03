namespace DevCraft.Core.Automation;

/// <summary>The structured result of <see cref="IGitInspector.ResetToBase"/>; <see cref="Output"/> carries git's text.</summary>
public sealed record GitSyncResult(GitSyncOutcome Outcome, string? Branch, string Output)
{
    public bool Succeeded => Outcome == GitSyncOutcome.Ok;
}
