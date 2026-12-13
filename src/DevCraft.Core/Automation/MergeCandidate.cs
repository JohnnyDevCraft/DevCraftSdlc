namespace DevCraft.Core.Automation;

/// <summary>A pull request that is ready by stored data; the last check decides (WI-145 R23). One merge per <paramref name="BaseKey"/>.</summary>
public sealed record MergeCandidate(PullRequestPoll Poll, string Head, string BaseRef, string BaseKey);
