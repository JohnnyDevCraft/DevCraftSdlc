using DevCraft.Core.Domain;

namespace DevCraft.Core.Api.Contracts;

/// <summary><c>GET /api/workitems/{id}</c>.</summary>
public sealed record WorkItemDetail(
    Guid Id,
    int Number,
    string DisplayNumber,
    string TitleId,
    string Name,
    string? Description,
    string? RepoSteps,
    string? AcceptanceCriteria,
    string? Dossier,
    WorkItemSystem System,
    string? ExternalId,
    string? ExternalUrl,
    WorkItemStatus Status,
    AutomationLevel AutomationLevel,
    DateTime DateCreated,
    DateTime? DateCompleted,
    string? LastError,
    DateTime? LastErrorAt,
    bool LastErrorDismissed,
    bool WaitingForRepoGroup,
    bool InitRunning,
    WorkItemInitFailure? InitFailure,
    string? ActiveRunLabel,
    IReadOnlyList<WorkItemActiveRun> ActiveRuns,
    IReadOnlyList<WorkItemWaitReason> WaitReasons,
    IReadOnlyList<WorkItemProjectLink> Projects,
    IReadOnlyList<WorkItemFeature> Features);
