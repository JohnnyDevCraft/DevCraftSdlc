using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Automation;
using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using DevCraft.Core.Workflow;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Core.Retrieval;

/// <summary>
/// Everything one Feature references for one request (WI-132 R1.3, R1.5, R1.9, R2.9): its documents, the Work Item and
/// Project fields, the linked library and the selected agent's skills and governance, plus the required log selection.
/// A resource ID outside this set does not belong to the Feature and is refused. The manifest, resource reads and
/// completion validation all load it the same way, so they agree on what is required (R4.8).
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

    private FeatureResourceSet(Feature feature, AgentRun? run, List<FeatureResource> resources, List<RequiredLog> requiredLogs, List<(Guid Id, string Name, FeatureStatus Status, Guid ProjectId, string Project)> siblings, ManifestNextStep nextStep)
    {
        NextStep = nextStep;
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

    /// <summary>The next step from the shared evaluator, resolved once so both revision sites agree (WI-140 R3.4).</summary>
    public ManifestNextStep NextStep { get; }

    public FeatureResource? Find(string id) => _byId.GetValueOrDefault(id);

    public static string FeatureField(Guid featureId, string field) => $"feature:{featureId}:{field}";

    public static string WorkItemField(Guid workItemId, string field) => $"workitem:{workItemId}:{field}";

    public static string ProjectField(Guid projectId, string field) => $"project:{projectId}:{field}";

    /// <summary>
    /// Loads the set for <paramref name="featureId"/>, or null when there is no such Feature. <paramref name="run"/> is an
    /// already validated run of this Feature (its agent's library and assignment apply), or null. With
    /// <paramref name="requiredLogs"/> false the required log selection is skipped and no log body is read (R2.10): a
    /// resource read or an acknowledgement only looks resources up, it never needs log revisions.
    /// </summary>
    public static FeatureResourceSet? Load(DevCraftDbContext db, Guid featureId, AgentRun? run, bool requiredLogs = true)
    {
        var feature = db.Features.AsNoTracking()
            .Include(f => f.Project).Include(f => f.WorkItem).Include(f => f.Repo).ThenInclude(r => r!.RepoGroup)
            .Include(f => f.Docs)
            .AsSplitQuery()
            .FirstOrDefault(f => f.Id == featureId);
        if (feature is null)
        {
            return null;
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

        foreach (var s in db.ProjectStandards.AsNoTracking().Where(l => l.ProjectId == project.Id).OrderBy(l => l.Standard.Name)
                     .Select(l => new { l.Standard.Id, l.Standard.Name, l.Standard.Content }).ToList())
        {
            resources.Add(new FeatureResource(s.Id.ToString(), s.Name, "standard", "standards", s.Content));
        }

        foreach (var a in db.ProjectArchitectures.AsNoTracking().Where(l => l.ProjectId == project.Id).OrderBy(l => l.Architecture.Name)
                     .Select(l => new { l.Architecture.Id, l.Architecture.Name, l.Architecture.Content }).ToList())
        {
            resources.Add(new FeatureResource(a.Id.ToString(), a.Name, "architecture", "architectures", a.Content));
        }

        var (skills, agentGovernance) = LibraryOf(db, feature, run);
        var governance = (db.ProjectGovernance.AsNoTracking().Where(l => l.ProjectId == project.Id)
                .Select(l => new { l.Governance.Id, l.Governance.Name, l.Governance.Content }).ToList())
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

        var selected = requiredLogs ? SelectRequiredLogs(db, feature, run) : [];
        var siblings = (db.Features.AsNoTracking().Where(f => f.WorkItemId == feature.WorkItemId && f.Id != feature.Id)
                .OrderBy(f => f.StartDate)
                .Select(f => new { f.Id, f.Name, f.Status, f.ProjectId, Project = f.Project.Name }).ToList())
            .Select(f => (f.Id, f.Name, f.Status, f.ProjectId, f.Project)).ToList();
        return new FeatureResourceSet(feature, run, resources, selected, siblings, ManifestNextStepResolver.Resolve(db, feature));
    }

    /// <summary>One required resource as completion validation sees it: its ID, revision and name.</summary>
    public sealed record RequiredItem(string Id, string Revision, string Name);

    /// <summary>
    /// Inline when short (D4: at most 2,000 characters, and small once escaped); otherwise a metadata field is a required
    /// reference (R1.4).
    /// </summary>
    public static bool IsInline(string text) =>
        text.Length <= ResponseBudget.InlineTextThreshold
        && ResponseBudget.McpSize(RetrievalJson.Serialize(text)) <= ResponseBudget.McpEnvelopeAllowanceBytes + 4 * ResponseBudget.InlineTextThreshold;

    /// <summary>
    /// Every resource the manifest marks required (R1.5, R4.8): each required log, each collection item, and each
    /// metadata field too large to inline. Order: logs newest first, then collections in manifest order, then fields.
    /// </summary>
    public IReadOnlyList<RequiredItem> Required()
    {
        var items = RequiredLogs.Select(l => new RequiredItem(l.Id.ToString(), l.Revision, l.Name)).ToList();
        foreach (var name in CollectionOrder.Skip(1))
        {
            items.AddRange(Resources.Where(r => r.Collection == name).Select(r => new RequiredItem(r.Id, ContentRevision.Of(r.Text), r.Name)));
        }

        items.AddRange(Resources.Where(r => r.Collection is null && !IsInline(r.Text)).Select(r => new RequiredItem(r.Id, ContentRevision.Of(r.Text), r.Name)));
        return items;
    }

    /// <summary>An open run: not ended and not yet reported.</summary>
    public static bool RunIsOpen(AgentRun run) => run.EndedAt is null && !run.Reported;

    /// <summary>
    /// The skills and governance of the agent doing the work (WI-132 R1.9): the run's own agent or review agent when a run
    /// is named, otherwise the agent the Feature's status selects.
    /// </summary>
    private static (List<(Guid Id, string Name, string Content)> Skills, List<(Guid Id, string Name, string Content)> Governance) LibraryOf(
        DevCraftDbContext db, Feature feature, AgentRun? run)
    {
        if (run?.ReviewAgentId is { } reviewAgentId)
        {
            var skills = db.ReviewAgentSkills.AsNoTracking().Where(s => s.ReviewAgentId == reviewAgentId)
                .Select(s => new { s.Skill.Id, s.Skill.Name, s.Skill.Content }).ToList();
            var governance = db.ReviewAgentGovernance.AsNoTracking().Where(g => g.ReviewAgentId == reviewAgentId)
                .Select(g => new { g.Governance.Id, g.Governance.Name, g.Governance.Content }).ToList();
            return (skills.Select(s => (s.Id, s.Name, s.Content)).ToList(), governance.Select(g => (g.Id, g.Name, g.Content)).ToList());
        }

        var agentId = run is not null ? run.AgentId : AgentSelector.Find(db, feature.ProjectId, feature.Status)?.Id;
        if (agentId is null)
        {
            return ([], []);
        }

        var agentSkills = db.AgentSkills.AsNoTracking().Where(s => s.AgentId == agentId)
            .Select(s => new { s.Skill.Id, s.Skill.Name, s.Skill.Content }).ToList();
        var agentGovernance = db.AgentGovernance.AsNoTracking().Where(g => g.AgentId == agentId)
            .Select(g => new { g.Governance.Id, g.Governance.Name, g.Governance.Content }).ToList();
        return (agentSkills.Select(s => (s.Id, s.Name, s.Content)).ToList(), agentGovernance.Select(g => (g.Id, g.Name, g.Content)).ToList());
    }

    /// <summary>The selector's choice for this assignment, with each entry's served-text revision (WI-132 R3, TASK-137).</summary>
    private static List<RequiredLog> SelectRequiredLogs(DevCraftDbContext db, Feature feature, AgentRun? run)
    {
        var facts = db.FeatureLogs.AsNoTracking().Where(l => l.FeatureId == feature.Id)
            .Select(l => new RequiredLogSelector.LogFacts(l.Id, l.Sequence, l.Type, l.Status, l.Iteration, l.LogDate, l.ResolvedAt))
            .ToList();
        var runs = db.AgentRuns.AsNoTracking().Where(r => r.FeatureId == feature.Id)
            .Select(r => new RequiredLogSelector.RunFacts(r.Kind, r.Status, r.Outcome, r.Reported, r.StartedAt, r.Iteration))
            .ToList();
        var assignment = RequiredLogSelector.For(run?.Kind, run?.Status is { } status && run.Kind == AgentRunKind.StepAgent ? status : feature.Status);
        var ids = RequiredLogSelector.Select(feature.Status, feature.Iteration, facts, runs, assignment);
        if (ids.Count == 0)
        {
            return [];
        }

        var selected = new List<RequiredLog>(ids.Count);
        foreach (var batch in ids.Chunk(200))
        {
            var rows = db.FeatureLogs.AsNoTracking().Where(l => batch.Contains(l.Id))
                .Select(l => new { l.Id, l.Sequence, l.Type, l.Status, l.Content, l.Origin, l.LogDate, l.ContentLength, l.ResolvedAt })
                .ToList();
            selected.AddRange(rows.Select(l => new RequiredLog(
                l.Id, l.Sequence, $"Log {l.Sequence}: {l.Type} in {l.Status}", l.ContentLength,
                ContentRevision.Of(LogText.Served(l.Content, l.Origin)), l.LogDate, LogText.Preview(l.Content, l.Origin), l.ResolvedAt is not null)));
        }

        return selected.OrderByDescending(l => l.Sequence).ToList();
    }
}
