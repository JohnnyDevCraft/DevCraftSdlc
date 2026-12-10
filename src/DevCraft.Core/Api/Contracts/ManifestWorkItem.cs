using DevCraft.Core.Domain;

namespace DevCraft.Core.Api.Contracts;

/// <summary>The Work Item's metadata in the manifest (WI-132 R1.2); its dossier is in the workItemDocuments collection.
/// <see cref="AutomationLevel"/> is context for agents (WI-140 R3.1).</summary>
public sealed record ManifestWorkItem(
    Guid Id,
    int Number,
    string TitleId,
    string Name,
    TextField Description,
    TextField RepoSteps,
    TextField AcceptanceCriteria,
    WorkItemSystem System,
    string? ExternalId,
    string? ExternalUrl,
    AutomationLevel AutomationLevel);
