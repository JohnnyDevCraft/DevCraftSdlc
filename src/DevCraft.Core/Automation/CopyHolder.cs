namespace DevCraft.Core.Automation;

/// <summary>One Work Item (and, for writers and reviews, one Feature) holding a working copy (D12).</summary>
public sealed record CopyHolder(
    Guid RepoId,
    CopyHolderKind Kind,
    Guid WorkItemId,
    int Number,
    string Title,
    Guid? FeatureId,
    string? FeatureName,
    Domain.FeatureStatus? Status,
    string? Branch,
    bool IsActive,
    Guid? RunId);
