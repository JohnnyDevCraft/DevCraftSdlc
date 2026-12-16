using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using DevCraft.Core.Git;
using DevCraft.Core.Logging;

namespace DevCraft.Core.Workflow;

/// <summary>One requested entry of a Work Item's Project list.</summary>
public sealed record ProjectLinkRequest(Guid ProjectId, bool Writes);

/// <summary>
/// The operator's changes to a Work Item's Project list (CL-001, AFC-7, AFC-7i). What a change does depends on the
/// Work Item's status; closed Work Items refuse every change. A Feature created for a new Writes link comes after its
/// Project's remote is refreshed from the working copies (WI-151 R1).
/// </summary>
public sealed class WorkItemProjectWorkflow(DevCraftDbContext db, IClock clock, ILocalGit? localGit = null, IServiceActivityLog? log = null)
{
    private readonly ILocalGit _local = localGit ?? new LocalGit();

    public const string ClosedWorkItem = "The Project list of a closed Work Item cannot change.";
    public const string InitRunning = "WorkItem Init is running; wait for it to finish.";

    private const string NotLinked = "That Project is not linked to this Work Item.";

    public WorkflowResult Add(Guid workItemId, Guid projectId, bool writes, bool confirm = false)
    {
        var current = Current(workItemId);
        return current.Any(l => l.ProjectId == projectId)
            ? WorkflowResult.Fail("That Project is already linked to this Work Item.")
            : Replace(workItemId, [.. current, new ProjectLinkRequest(projectId, writes)], confirm);
    }

    public WorkflowResult Remove(Guid workItemId, Guid projectId, bool confirm = false)
    {
        var current = Current(workItemId);
        return current.All(l => l.ProjectId != projectId)
            ? WorkflowResult.Fail(NotLinked)
            : Replace(workItemId, current.Where(l => l.ProjectId != projectId).ToList(), confirm);
    }

    public WorkflowResult SetWrites(Guid workItemId, Guid projectId, bool writes, bool confirm = false)
    {
        var current = Current(workItemId);
        return current.All(l => l.ProjectId != projectId)
            ? WorkflowResult.Fail(NotLinked)
            : Replace(workItemId, current.Select(l => l.ProjectId == projectId ? l with { Writes = writes } : l).ToList(), confirm);
    }

    /// <summary>Checks a requested list on its own: known Projects, each linked once.</summary>
    public WorkflowResult Validate(IReadOnlyList<ProjectLinkRequest> requested)
    {
        if (requested.GroupBy(r => r.ProjectId).Any(g => g.Count() > 1))
        {
            return WorkflowResult.Fail("A Project can be linked only once.");
        }

        var known = db.Projects.Select(p => p.Id).ToHashSet();
        return requested.Any(r => !known.Contains(r.ProjectId)) ? WorkflowResult.Fail("Unknown Project.") : WorkflowResult.Success;
    }

    /// <summary>Sets the whole list, as the New and Edit form does (AFC-7i).</summary>
    public WorkflowResult Replace(Guid workItemId, IReadOnlyList<ProjectLinkRequest> requested, bool confirm)
    {
        var item = db.WorkItems.FirstOrDefault(w => w.Id == workItemId);
        if (item is null)
        {
            return WorkflowResult.Fail("Work Item not found.");
        }

        if (item.Status is WorkItemStatus.Complete or WorkItemStatus.Canceled)
        {
            return WorkflowResult.Fail(ClosedWorkItem);
        }

        var invalid = Validate(requested);
        if (!invalid.Ok)
        {
            return invalid;
        }

        var links = db.WorkItemProjects.Where(p => p.WorkItemId == workItemId).ToList();
        if (!Changes(links, requested))
        {
            return WorkflowResult.Success;
        }

        var check = BeforeChange(item, links, requested, confirm);
        if (!check.Ok)
        {
            return check;
        }

        Apply(item, links, requested);
        db.SaveChanges();
        new WorkItemWorkflow(db, clock).RollUp(item.Id);
        return WorkflowResult.Success;
    }

    /// <summary>Status-dependent checks before the list changes.</summary>
    private WorkflowResult BeforeChange(WorkItem item, List<WorkItemProject> links, IReadOnlyList<ProjectLinkRequest> requested, bool confirm)
    {
        // The agent works from the list it was given; an edit now would race its report (ANALYSIS-005).
        if (db.AgentRuns.Any(r => r.WorkItemId == item.Id && r.Kind == AgentRunKind.WorkInit && r.EndedAt == null))
        {
            return WorkflowResult.Fail(InitRunning);
        }

        // Once Features exist, removing or downgrading a Writes link cancels that Project's open Feature (CL-009).
        var canceled = FeaturesToCancel(item.Id, links, requested);
        if (canceled.Count > 0 && !confirm)
        {
            var names = string.Join(", ", canceled.Select(f => $"'{f.Name}'"));
            return WorkflowResult.NeedsConfirmation($"This change cancels the open Feature {names}. Continue?");
        }

        return WorkflowResult.Success;
    }

    private List<Feature> FeaturesToCancel(Guid workItemId, List<WorkItemProject> links, IReadOnlyList<ProjectLinkRequest> requested)
    {
        var lost = links.Where(l => l.Writes && !requested.Any(r => r.ProjectId == l.ProjectId && r.Writes)).Select(l => l.ProjectId).ToHashSet();
        return lost.Count == 0
            ? []
            : db.Features.Where(f => f.WorkItemId == workItemId && lost.Contains(f.ProjectId)).ToList().Where(f => FeatureLifecycle.IsOpen(f.Status)).ToList();
    }

    private void Apply(WorkItem item, List<WorkItemProject> links, IReadOnlyList<ProjectLinkRequest> requested)
    {
        if (db.Features.Any(f => f.WorkItemId == item.Id))
        {
            KeepFeaturesInStep(item, links, requested);
        }

        // A plan waiting for a Repo Group no longer matches the list: discard it so Init reruns (CL-007).
        if (item.Status == WorkItemStatus.Ready && item.InitPlan is not null)
        {
            item.InitPlan = null;
            item.ClearError();
        }

        foreach (var link in links.Where(l => requested.All(r => r.ProjectId != l.ProjectId)))
        {
            WorkItemProjectLinkFactory.Remove(db, link, clock.UtcNow);
        }

        foreach (var request in requested)
        {
            var link = links.FirstOrDefault(l => l.ProjectId == request.ProjectId);
            if (link is null)
            {
                db.WorkItemProjects.Add(WorkItemProjectLinkFactory.Create(db, item.Id, request.ProjectId, request.Writes));
            }
            else if (link.Writes != request.Writes)
            {
                link.Writes = request.Writes;
                link.ChangedByAgent = false;
            }
        }
    }

    /// <summary>A new Writes link gets a Discovery Feature; a lost Writes link cancels its open Feature (CL-009).</summary>
    private void KeepFeaturesInStep(WorkItem item, List<WorkItemProject> links, IReadOnlyList<ProjectLinkRequest> requested)
    {
        var features = new FeatureWorkflow(db, clock);
        foreach (var feature in FeaturesToCancel(item.Id, links, requested))
        {
            features.CancelLoaded(feature);
        }

        var open = db.Features.Where(f => f.WorkItemId == item.Id).ToList().Where(f => FeatureLifecycle.IsOpen(f.Status)).Select(f => f.ProjectId).ToHashSet();
        foreach (var request in requested.Where(r => r.Writes && !open.Contains(r.ProjectId)))
        {
            var project = db.Projects.Single(p => p.Id == request.ProjectId);
            new ProjectRemoteRefresher(db, _local, log).Refresh(project, "Writes link added");
            var feature = new Feature
            {
                Name = ManagerSync.ManagerNameLimit.Shorten($"{item.Name} - {project.Name}"),
                Description = item.Description ?? "",
                ProjectId = project.Id,
                WorkItemId = item.Id,
                Status = FeatureStatus.Discovery,
                StartDate = clock.UtcNow,
                StatusChangedAt = clock.UtcNow,
            };
            if (!string.IsNullOrWhiteSpace(item.Dossier))
            {
                feature.Docs.Add(new FeatureDoc { Type = FileType.WorkItemDossier, Contents = item.Dossier });
            }

            db.Features.Add(feature);
        }
    }

    private static bool Changes(List<WorkItemProject> links, IReadOnlyList<ProjectLinkRequest> requested) =>
        links.Count != requested.Count
        || requested.Any(r => links.All(l => l.ProjectId != r.ProjectId || l.Writes != r.Writes));

    private List<ProjectLinkRequest> Current(Guid workItemId) =>
        db.WorkItemProjects.Where(p => p.WorkItemId == workItemId).Select(p => new ProjectLinkRequest(p.ProjectId, p.Writes)).ToList();
}
