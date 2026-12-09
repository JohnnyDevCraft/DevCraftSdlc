using DevCraft.Core.Domain;

namespace DevCraft.Core.Api.Contracts;

/// <summary>The Feature's own metadata in the manifest (WI-132 R1.2). <see cref="Iteration"/> is null when unknown.</summary>
public sealed record ManifestFeature(
    Guid Id,
    string Name,
    TextField Description,
    FeatureStatus Status,
    int? Iteration,
    string? Branch,
    string? PullRequestUrl,
    string? WorkingCopy,
    Guid ProjectId,
    Guid WorkItemId);
