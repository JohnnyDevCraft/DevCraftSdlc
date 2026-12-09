using DevCraft.Core.Automation;
using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using DevCraft.Core.Retrieval;
using DevCraft.Core.Workflow;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Service.Operations.Retrieval;

/// <summary>
/// Everything one Feature references for one request (WI-132 R1.3, R1.5, R1.9, R2.9): its documents, the Work Item and
/// Project fields, the linked library and the selected agent's skills and governance, plus the required log selection.
/// A resource ID outside this set does not belong to the Feature and is refused.
/// </summary>
public sealed class FeatureResourceSet
{
    public static readonly string[] CollectionOrder =
        ["requiredLogs", "featureDocuments", "workItemDocuments", "projectDocuments", "standards", "architectures", "governance", "skills"];

    private static readonly (string Field, Func<Project, string?> Read)[] ProjectFields =
    [
        ("architecture", p => p.Architecture),
        ("discovery", p => p.Discovery),
        ("theme", p => p.Theme),
        ("design", p => p.Design),
        ("standards", p => p.Standards),
        ("model", p => p.Model),
        ("governance", p => p.Governance),
    ];

    private readonly Dictionary<string, FeatureResource> _byId = new(StringComparer.Ordinal);

    private FeatureResourceSet(Feature feature, AgentRun? run, List<FeatureResource> resources, List<RequiredLog> requiredLogs, List<(Guid Id, string Name, FeatureStatus Status, Guid ProjectId, string Project)> siblings)
    {
        Feature = feature;
        Run = run;
        Resources = resources;
        RequiredLogs = requiredLogs;
        Siblings = siblings;
        foreach (var resource in resources)
        {
            _byId.TryAdd(resource.Id, resource);
        }
    }

    /// <summary>A required log entry: its metadata and the revision of its served text.</summary>
    public sealed record RequiredLog(Guid Id, long Sequence, string Name, int ContentLength, string Revision, DateTime? Timestamp, string Preview, bool Resolved);

    public Feature Feature { get; }

    public AgentRun? Run { get; }

    public List<FeatureResource> Resources { get; }

    public List<RequiredLog> RequiredLogs { get; }

    public List<(Guid Id, string Name, FeatureStatus Status, Guid ProjectId, string Project)> Siblings { get; }

    public FeatureResource? Find(string id) => _byId.GetValueOrDefault(id);

    public static string FeatureField(Guid featureId, string field) => $"feature:{featureId}:{field}";

    public static string WorkItemField(Guid workItemId, string field) => $"workitem:{workItemId}:{field}";

    public static string ProjectField(Guid projectId, string field) => $"project:{projectId}:{field}";

    /// <summary>The outcome of loading: the set, or why the request is refused.</summary>
    public sealed record LoadResult(FeatureResourceSet? Set, IResult? Refusal);

    /// <summary>
    /// Loads the set. A run ID must name an open run of this Feature (WI-132 A9); otherwise the request is refused and
    /// nothing is recorded.
    /// </summary>
    public static async Task<LoadResult> LoadAsync(DevCraftDbContext db, Guid featureId, Guid? runId, CancellationToken cancellationToken)
    {
        var feature = await db.Features.AsNoTracking()
            .Include(f => f.Project).Include(f => f.WorkItem).Include(f => f.Repo).ThenInclude(r => r!.RepoGroup)
            .Include(f => f.Docs)
            .AsSplitQuery()
            .FirstOrDefaultAsync(f => f.Id == featureId, cancellationToken);
        if (feature is null)
        {
            return new LoadResult(null, RetrievalResults.NotFound("Feature not found."));
        }

        AgentRun? run = null;
        if (runId is { } id)
        {
            run = await db.AgentRuns.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id, cancellationToken);
            if (run is null || run.FeatureId != featureId)
            {
                return new LoadResult(null, RetrievalResults.NotFound("No such run on this Feature."));
            }

            if (!RunIsOpen(run))
            {
                return new LoadResult(null, RetrievalResults.Conflict("run_closed", "This run has ended or already reported; nothing was recorded for it."));
            }
        }

        var resources = new List<FeatureResource>();
        var project = feature.Project;
        var workItem = feature.WorkItem;
        resources.Add(new FeatureResource(FeatureField(feature.Id, "description"), "Feature description", "featureField", null, feature.Description ?? ""));
        resources.Add(new FeatureResource(WorkItemField(workItem.Id, "description"), "Work Item description", "workItemField", null, workItem.Description ?? ""));
        resources.Add(new FeatureResource(WorkItemField(workItem.Id, "repoSteps"), "Work Item reproduction steps", "workItemField", null, workItem.RepoSteps ?? ""));
        resources.Add(new FeatureResource(WorkItemField(workItem.Id, "acceptanceCriteria"), "Work Item acceptance criteria", "workItemField", null, workItem.AcceptanceCriteria ?? ""));
        resources.Add(new FeatureResource(ProjectField(project.Id, "description"), "Project description", "projectField", null, project.Description ?? ""));

        foreach (var doc in feature.Docs.OrderBy(d => d.Type).ThenBy(d => d.FileName))
        {
            var name = doc.Type == FileType.Attachment ? $"Attachment {doc.FileName}" : doc.Type.ToString();
            resources.Add(new FeatureResource(doc.Id.ToString(), name, "featureDocument", "featureDocuments", doc.Contents));
        }

        if (!string.IsNullOrEmpty(workItem.Dossier))
        {
            resources.Add(new FeatureResource(WorkItemField(workItem.Id, "dossier"), "Work Item dossier", "workItemDossier", "workItemDocuments", workItem.Dossier));
        }

        foreach (var (field, read) in ProjectFields)
        {
            if (read(project) is { Length: > 0 } text)
            {
                resources.Add(new FeatureResource(ProjectField(project.Id, field), $"Project {field}", "projectDocument", "projectDocuments", text));
            }
        }

        foreach (var s in await db.ProjectStandards.AsNoTracking().Where(l => l.ProjectId == project.Id).OrderBy(l => l.Standard.Name)
                     .Select(l => new { l.Standard.Id, l.Standard.Name, l.Standard.Content }).ToListAsync(cancellationToken))
        {
            resources.Add(new FeatureResource(s.Id.ToString(), s.Name, "standard", "standards", s.Content));
        }

        foreach (var a in await db.ProjectArchitectures.AsNoTracking().Where(l => l.ProjectId == project.Id).OrderBy(l => l.Architecture.Name)
                     .Select(l => new { l.Architecture.Id, l.Architecture.Name, l.Architecture.Content }).ToListAsync(cancellationToken))
        {
            resources.Add(new FeatureResource(a.Id.ToString(), a.Name, "architecture", "architectures", a.Content));
        }

        var (skills, agentGovernance) = await LibraryOfAsync(db, feature, run, cancellationToken);
        var governance = (await db.ProjectGovernance.AsNoTracking().Where(l => l.ProjectId == project.Id)
                .Select(l => new { l.Governance.Id, l.Governance.Name, l.Governance.Content }).ToListAsync(cancellationToken))
            .Select(g => (g.Id, g.Name, g.Content))
            .Concat(agentGovernance)
            .DistinctBy(g => g.Id) // R1.8: by ID, never by name
            .OrderBy(g => g.Name, StringComparer.Ordinal).ThenBy(g => g.Id);
        foreach (var (gid, name, content) in governance)
        {
            resources.Add(new FeatureResource(gid.ToString(), name, "governance", "governance", content));
        }

        foreach (var (sid, name, content) in skills.DistinctBy(s => s.Id).OrderBy(s => s.Name, StringComparer.Ordinal))
        {
            resources.Add(new FeatureResource(sid.ToString(), name, "skill", "skills", content));
        }

        var requiredLogs = await RequiredLogsAsync(db, feature, run, cancellationToken);
        var siblings = (await db.Features.AsNoTracking().Where(f => f.WorkItemId == feature.WorkItemId && f.Id != feature.Id)
                .OrderBy(f => f.StartDate)
                .Select(f => new { f.Id, f.Name, f.Status, f.ProjectId, Project = f.Project.Name }).ToListAsync(cancellationToken))
            .Select(f => (f.Id, f.Name, f.Status, f.ProjectId, f.Project)).ToList();
        return new LoadResult(new FeatureResourceSet(feature, run, resources, requiredLogs, siblings), null);
    }

    /// <summary>An open run: not ended and not yet reported.</summary>
    public static bool RunIsOpen(AgentRun run) => run.EndedAt is null && !run.Reported;

    /// <summary>
    /// The skills and governance of the agent doing the work (WI-132 R1.9): the run's own agent or review agent when a run
    /// is named, otherwise the agent the Feature's status selects.
    /// </summary>
    private static async Task<(List<(Guid Id, string Name, string Content)> Skills, List<(Guid Id, string Name, string Content)> Governance)> LibraryOfAsync(
        DevCraftDbContext db, Feature feature, AgentRun? run, CancellationToken cancellationToken)
    {
        if (run?.ReviewAgentId is { } reviewAgentId)
        {
            var skills = await db.ReviewAgentSkills.AsNoTracking().Where(s => s.ReviewAgentId == reviewAgentId)
                .Select(s => new { s.Skill.Id, s.Skill.Name, s.Skill.Content }).ToListAsync(cancellationToken);
            var governance = await db.ReviewAgentGovernance.AsNoTracking().Where(g => g.ReviewAgentId == reviewAgentId)
                .Select(g => new { g.Governance.Id, g.Governance.Name, g.Governance.Content }).ToListAsync(cancellationToken);
            return (skills.Select(s => (s.Id, s.Name, s.Content)).ToList(), governance.Select(g => (g.Id, g.Name, g.Content)).ToList());
        }

        var agentId = run is not null ? run.AgentId : AgentSelector.Find(db, feature.ProjectId, feature.Status)?.Id;
        if (agentId is null)
        {
            return ([], []);
        }

        var agentSkills = await db.AgentSkills.AsNoTracking().Where(s => s.AgentId == agentId)
            .Select(s => new { s.Skill.Id, s.Skill.Name, s.Skill.Content }).ToListAsync(cancellationToken);
        var agentGovernance = await db.AgentGovernance.AsNoTracking().Where(g => g.AgentId == agentId)
            .Select(g => new { g.Governance.Id, g.Governance.Name, g.Governance.Content }).ToListAsync(cancellationToken);
        return (agentSkills.Select(s => (s.Id, s.Name, s.Content)).ToList(), agentGovernance.Select(g => (g.Id, g.Name, g.Content)).ToList());
    }

    /// <summary>The selector's choice for this assignment, with each entry's served-text revision (WI-132 R3, TASK-137).</summary>
    private static async Task<List<RequiredLog>> RequiredLogsAsync(DevCraftDbContext db, Feature feature, AgentRun? run, CancellationToken cancellationToken)
    {
        var facts = await db.FeatureLogs.AsNoTracking().Where(l => l.FeatureId == feature.Id)
            .Select(l => new RequiredLogSelector.LogFacts(l.Id, l.Sequence, l.Type, l.Status, l.Iteration, l.LogDate, l.ResolvedAt))
            .ToListAsync(cancellationToken);
        var runs = await db.AgentRuns.AsNoTracking().Where(r => r.FeatureId == feature.Id)
            .Select(r => new RequiredLogSelector.RunFacts(r.Kind, r.Status, r.Outcome, r.Reported, r.StartedAt, r.Iteration))
            .ToListAsync(cancellationToken);
        var assignment = RequiredLogSelector.For(run?.Kind, run?.Status is { } status && run.Kind == AgentRunKind.StepAgent ? status : feature.Status);
        var ids = RequiredLogSelector.Select(feature.Status, feature.Iteration, facts, runs, assignment);
        if (ids.Count == 0)
        {
            return [];
        }

        var selected = new List<RequiredLog>(ids.Count);
        foreach (var batch in ids.Chunk(200))
        {
            var rows = await db.FeatureLogs.AsNoTracking().Where(l => batch.Contains(l.Id))
                .Select(l => new { l.Id, l.Sequence, l.Type, l.Status, l.Content, l.Origin, l.LogDate, l.ContentLength, l.ResolvedAt })
                .ToListAsync(cancellationToken);
            selected.AddRange(rows.Select(l => new RequiredLog(
                l.Id, l.Sequence, $"Log {l.Sequence}: {l.Type} in {l.Status}", l.ContentLength,
                ContentRevision.Of(LogText.Served(l.Content, l.Origin)), l.LogDate, LogText.Preview(l.Content, l.Origin), l.ResolvedAt is not null)));
        }

        return selected.OrderByDescending(l => l.Sequence).ToList();
    }
}
