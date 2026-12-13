namespace DevCraft.Core.Automation;

/// <summary>A pull request that is due for a read. The read happens without the loop's lock.</summary>
public sealed record PullRequestPoll(Guid FeatureId, string Url, PullRequestLocation Location, string Branch);
