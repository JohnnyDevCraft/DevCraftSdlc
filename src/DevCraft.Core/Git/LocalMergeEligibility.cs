namespace DevCraft.Core.Git;

/// <summary>Whether the clients offer Merge Locally, and why not (WI-143 R10.10): one service-side answer for the UI and the CLI.</summary>
public sealed record LocalMergeEligibility(bool CanMerge, string? Reason);
