using DevCraft.Core.Api.Contracts;

namespace DevCraft.Cli.Board;

/// <summary>What the Release / Make safe and release flow needs, from a Board card or a Work Item's Feature row.</summary>
public sealed record ReleasableFeature(Guid Id, string Name, string? Branch, string? WorkingCopy)
{
    public static ReleasableFeature From(FeatureCard card) => new(card.Id, card.Name, card.Branch, card.WorkingCopy);

    public static ReleasableFeature From(WorkItemFeature feature) => new(feature.Id, feature.Name, feature.Branch, feature.WorkingCopy);
}
