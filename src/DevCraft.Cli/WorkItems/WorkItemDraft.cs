using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Domain;
using DevCraft.Core.Workflow;

namespace DevCraft.Cli.WorkItems;

/// <summary>The fields the Work Item form edits, as the UI's form holds them (empty text, never null).</summary>
internal sealed record WorkItemDraft(
    string Name,
    WorkItemSystem System,
    AutomationLevel Automation,
    string ExternalId,
    string ExternalUrl,
    string Description,
    string RepoSteps,
    string AcceptanceCriteria)
{
    /// <summary>A new Work Item's defaults, as the UI's New form: AdHoc and automation None.</summary>
    public static readonly WorkItemDraft Empty = new("", WorkItemSystem.AdHoc, AutomationLevel.None, "", "", "", "", "");

    public static WorkItemDraft From(WorkItemDetail w) => new(
        w.Name, w.System, w.AutomationLevel, w.ExternalId ?? "", w.ExternalUrl ?? "", w.Description ?? "", w.RepoSteps ?? "", w.AcceptanceCriteria ?? "");

    /// <summary>The request body; <paramref name="projects"/> is null for an edit, so no link is replaced (AN-02).</summary>
    public WorkItemRequest ToRequest(IReadOnlyList<ProjectLinkRequest>? projects) =>
        new(Name.Trim(), Description, RepoSteps, AcceptanceCriteria, System, ExternalId.Trim(), ExternalUrl.Trim(), Automation, null, projects);
}
