using DevCraft.Core.Domain;

namespace DevCraft.Core.Api.Contracts;

public sealed record WorkItemFeature(
    Guid Id,
    string Name,
    FeatureStatus Status,
    string? Branch,
    string? PullRequestUrl,
    string Project,
    string? RepoGroup,
    string? WorkingCopy,
    bool Running);
