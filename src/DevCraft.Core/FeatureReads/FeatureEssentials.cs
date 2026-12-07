using DevCraft.Core.Domain;

namespace DevCraft.Core.FeatureReads;

/// <summary>What the bootstrap says about the Feature itself.</summary>
public sealed record FeatureEssentials(Guid Id, string Name, FeatureStatus Status, string? Branch, string? PullRequestUrl, string? WorkingCopy);
