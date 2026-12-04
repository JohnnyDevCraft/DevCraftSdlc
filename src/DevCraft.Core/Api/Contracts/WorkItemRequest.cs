using System.Text.Json.Serialization;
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
    // Omitted rather than sent as null, so an update can never be read as replacing the links (R3.6).
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<ProjectLinkRequest>? Projects = null,
    bool ConfirmProjects = false);
