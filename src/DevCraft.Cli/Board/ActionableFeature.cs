using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Domain;

namespace DevCraft.Cli.Board;

/// <summary>
/// What the Feature action list needs, from a Board card or a Work Item's Feature row (WI-143 D4, D13), like the UI's
/// <c>ActionableFeature</c> in <c>feature-actions.service.ts</c>.
/// </summary>
public sealed record ActionableFeature(
    Guid Id,
    string Name,
    FeatureStatus Status,
    string? Branch,
    bool IsActive,
    bool WaitingForOperator,
    string? WorkingCopy,
    bool CanMergeLocally)
{
    public static ActionableFeature From(FeatureCard card) =>
        new(card.Id, card.Name, card.Status, card.Branch, card.IsActive, card.WaitingForOperator, card.WorkingCopy, card.CanMergeLocally);

    /// <summary>A row from a pre-rc.1 service carries only <c>Running</c>; it stands in for <c>IsActive</c>.</summary>
    public static ActionableFeature From(WorkItemFeature row) =>
        new(row.Id, row.Name, row.Status, row.Branch, row.IsActive || row.Running, row.WaitingForOperator, row.WorkingCopy, row.CanMergeLocally);
}
