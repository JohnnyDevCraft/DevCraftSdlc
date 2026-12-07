using DevCraft.Core.Domain;

namespace DevCraft.Core.FeatureReads;

/// <summary>What the bootstrap says about the Work Item; <see cref="TitleId"/> is the ID pull request titles use.</summary>
public sealed record WorkItemEssentials(
    Guid Id,
    int Number,
    string TitleId,
    string Name,
    WorkItemSystem System,
    string? ExternalId,
    string? ExternalUrl,
    IReadOnlyList<TextField> Fields);
