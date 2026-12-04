using DevCraft.Core.Domain;
using DevCraft.Core.Workflow;

namespace DevCraft.Core.Api.Contracts;

public sealed record WorkItemRequest(
    string? Name,
    string? Description,
    string? RepoSteps,
    string? AcceptanceCriteria,
    WorkItemSystem? System,
    string? ExternalId,
    string? ExternalUrl,
    AutomationLevel? AutomationLevel,
    string? Dossier,
    IReadOnlyList<ProjectLinkRequest>? Projects = null,
    bool ConfirmProjects = false);
