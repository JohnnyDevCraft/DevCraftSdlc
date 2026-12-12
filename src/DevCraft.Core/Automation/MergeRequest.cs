namespace DevCraft.Core.Automation;

/// <summary>The one request DevCraft sends for a head, after its intent was saved (WI-145 R24, R25).</summary>
public sealed record MergeRequest(PullRequestPoll Poll, string PullRequestId, string Head, MergeMethod Method);
