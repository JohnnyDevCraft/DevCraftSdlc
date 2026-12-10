using DevCraft.Core.Domain;

namespace DevCraft.Core.Announce;

/// <summary>
/// One committed fact (WI-140 R5.2). Names are loaded when the announcement is composed, so capture stays cheap.
/// <see cref="FeatureFrom"/>/<see cref="WorkItemFrom"/> are null for a creation.
/// </summary>
public sealed record AnnouncementEvent(
    Guid EventId,
    AnnouncementFact Fact,
    Guid WorkItemId,
    Guid? FeatureId,
    DateTime CommittedAt,
    AnnounceOrigin Origin)
{
    public FeatureStatus? FeatureFrom { get; init; }

    public FeatureStatus? FeatureTo { get; init; }

    public WorkItemStatus? WorkItemFrom { get; init; }

    public WorkItemStatus? WorkItemTo { get; init; }

    /// <summary>True when this is a Work Item status change (not a Feature one).</summary>
    public bool IsWorkItemChange => Fact == AnnouncementFact.StatusChange && FeatureId is null;

    public Guid? RunId { get; init; }

    public AgentRunKind? RunKind { get; init; }

    public AgentRunOutcome? RunOutcome { get; init; }

    /// <summary>The run's Feature status (for a report), e.g. Implementation for complete-implementation.</summary>
    public FeatureStatus? RunStatus { get; init; }

    public DateTime? EscalatedAt { get; init; }

    /// <summary>The agent's cleaned announce text, if any (R1.3).</summary>
    public string? AgentText { get; init; }
}
