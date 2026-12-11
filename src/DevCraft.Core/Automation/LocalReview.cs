namespace DevCraft.Core.Automation;

/// <summary>What a local-diff review reads (WI-143 R8.2): the base and feature refs, their merge base and the feature tip.</summary>
public sealed record LocalReview(string BaseBranch, string FeatureBranch, string? MergeBase, string Tip);
