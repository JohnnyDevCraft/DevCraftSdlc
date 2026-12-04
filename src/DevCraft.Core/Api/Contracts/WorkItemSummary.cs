using DevCraft.Core.Domain;

namespace DevCraft.Core.Api.Contracts;

/// <summary>
/// A row of <c>GET /api/workitems</c>; also the body POST and PUT return. <c>Projects</c> is last so the earlier JSON
/// order is unchanged (Beta 12 R3.3).
/// </summary>
public sealed record WorkItemSummary(
    Guid Id,
    int Number,
    string DisplayNumber,
    string TitleId,
    string Name,
    WorkItemSystem System,
    string? ExternalId,
    string? ExternalUrl,
    WorkItemStatus Status,
    AutomationLevel AutomationLevel,
    DateTime DateCreated,
    DateTime? DateCompleted,
    string? LastError,
    int FeatureCount,
    int ActiveRunCount,
    string? ActiveRunLabel,
    IReadOnlyList<WorkItemSummaryProject> Projects);
