namespace DevCraft.Core.Api.Contracts;

/// <summary>What a confirmed Merge Locally would do (WI-143 R10.2, A8).</summary>
public sealed record MergeLocallyPreview(
    string Repository,
    string FeatureBranch,
    string BaseBranch,
    string? ReviewedCommit,
    string Tip,
    string Method,
    bool CompletesFeature);
