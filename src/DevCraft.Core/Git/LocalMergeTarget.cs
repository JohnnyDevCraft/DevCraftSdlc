namespace DevCraft.Core.Git;

/// <summary>What Merge Locally merges (WI-143 R10.2): the copy, the feature branch, the base, the tip and the reviewed commit.</summary>
public sealed record LocalMergeTarget(string Path, string FeatureBranch, string BaseBranch, string Tip, string? ReviewedCommit);
