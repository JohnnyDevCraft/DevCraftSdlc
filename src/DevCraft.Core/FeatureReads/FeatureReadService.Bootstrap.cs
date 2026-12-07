using DevCraft.Core.Automation;
using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using DevCraft.Core.Workflow;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Core.FeatureReads;

public sealed partial class FeatureReadService
{
    private const string RunNotFound = "Run not found for this Feature.";
    private const string ResourceNotFound = "Resource not found.";

    /// <summary>
    /// The bounded bootstrap (WI-8 TASK-401 to TASK-404). Manifests come first; Work Item text is inlined only while the
    /// response fits, and the first log page is shortened before anything else is left out. Nothing is truncated.
    /// </summary>
    public async Task<ReadResult<FeatureBootstrap>> BootstrapAsync(Guid featureId, Guid? runId, int manifestOffset = 0, CancellationToken cancellationToken = default)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        var feature = await db.Features.AsNoTracking()
            .Include(f => f.Project).Include(f => f.WorkItem).Include(f => f.Repo).ThenInclude(r => r!.RepoGroup)
            .FirstOrDefaultAsync(f => f.Id == featureId, cancellationToken);
        if (feature is null)
        {
            return ReadResult<FeatureBootstrap>.NotFound(FeatureNotFound);
        }

        var agent = await ResolveAgent(db, feature, runId, cancellationToken);
        if (agent is null)
        {
            return ReadResult<FeatureBootstrap>.NotFound(RunNotFound);
        }

        if (manifestOffset < 0)
        {
            return ReadResult<FeatureBootstrap>.Invalid("manifestOffset must not be negative.");
        }

        var run = agent.Run ?? await db.AgentRuns.AsNoTracking()
            .Where(r => r.FeatureId == featureId && r.EndedAt == null)
            .OrderByDescending(r => r.StartedAt)
            .FirstOrDefaultAsync(cancellationToken);
        var manifest = (await Resources(db, feature, agent, cancellationToken))
            .Where(r => r.Kind != "workitem")
            .Select(r => new ManifestEntry(r.Kind, r.Id, r.Name, ServedText.For(r.Content, null, token).Length, FeatureReadRoutes.Resource(featureId, r.Kind, r.Id, runId)))
            .ToList();
        var fields = WorkItemFields(feature.WorkItem)
            .Select(f => (Field: new TextField(f.Name, ServedText.For(f.Content, null, token).Length, FeatureReadRoutes.Resource(featureId, "workitem", f.Name, runId), null), Text: ServedText.For(f.Content, null, token)))
            .ToList();
        var summary = await Summary(db, featureId, cancellationToken);
        var rows = await LogIndexQuery.Page(db.FeatureLogs.AsNoTracking(), featureId, LogIndexRequest.Default, null, LogIndexRequest.DefaultLimit + 1)
            .Select(LogIndexQuery.Row).ToListAsync(cancellationToken);
        var handoff = await HandoffLinkFor(db, feature, run, runId, cancellationToken);

        var shell = new FeatureBootstrap(
            new FeatureEssentials(feature.Id, feature.Name, feature.Status, feature.Branch, feature.PullRequestUrl, feature.Repo is null ? null : WorkingCopyAllocator.PathOf(feature.Repo)),
            new WorkItemEssentials(feature.WorkItem.Id, feature.WorkItem.Number, feature.WorkItem.TitleId, feature.WorkItem.Name, feature.WorkItem.System,
                feature.WorkItem.ExternalId, feature.WorkItem.ExternalUrl, fields.Select(f => f.Field).ToList()),
            run is null ? null : new RunEssentials(run.Id, run.Kind, run.Status, run.StartedAt),
            new ProjectEssentials(feature.Project.Id, feature.Project.Name, feature.Project.RemoteRepoUrl),
            summary,
            new LogIndexPage([], summary.Count > 0, null, BudgetInfo.Current),
            handoff,
            [],
            false,
            null,
            BudgetInfo.Current);

        // 1. The manifest, paged when it alone would not fit.
        var listed = new List<ManifestEntry>();
        foreach (var entry in manifest.Skip(manifestOffset))
        {
            listed.Add(entry);
            if (!ResponseBudget.Fits(ServiceJson.Serialize(shell with { Manifest = listed, ManifestHasMore = true, ManifestNextPath = ManifestPath(featureId, runId, manifestOffset + listed.Count) })) && listed.Count > 1)
            {
                listed.RemoveAt(listed.Count - 1);
                break;
            }
        }

        var more = manifestOffset + listed.Count < manifest.Count;
        shell = shell with { Manifest = listed, ManifestHasMore = more, ManifestNextPath = more ? ManifestPath(featureId, runId, manifestOffset + listed.Count) : null };

        // 2. Work Item text, smallest first, while it fits.
        var shown = fields.Select(f => f.Field).ToList();
        foreach (var index in Enumerable.Range(0, fields.Count).OrderBy(i => fields[i].Text.Length))
        {
            var candidate = shown.ToList();
            candidate[index] = candidate[index] with { Content = fields[index].Text };
            if (ResponseBudget.Fits(ServiceJson.Serialize(shell with { WorkItem = shell.WorkItem with { Fields = candidate } })))
            {
                shown = candidate;
            }
        }

        shell = shell with { WorkItem = shell.WorkItem with { Fields = shown } };

        // 3. The first log page, as long as it still fits.
        var filter = LogIndexRequest.Default.FilterHash();
        var items = new List<LogIndexItem>();
        var included = 0;
        foreach (var row in rows.Take(LogIndexRequest.DefaultLimit))
        {
            items.Add(Item(featureId, row));
            var page = new LogIndexPage(items, true, cursors.Issue(featureId, filter, row.LogDate, row.Id), BudgetInfo.Current);
            if (!ResponseBudget.Fits(ServiceJson.Serialize(shell with { Logs = page })))
            {
                items.RemoveAt(items.Count - 1);
                break;
            }

            included++;
        }

        var hasMore = included < rows.Count;
        var cursor = hasMore && included > 0 ? cursors.Issue(featureId, filter, rows[included - 1].LogDate, rows[included - 1].Id) : null;
        return ReadResult<FeatureBootstrap>.Ok(shell with { Logs = new LogIndexPage(items, hasMore, cursor, BudgetInfo.Current) });
    }

    /// <summary>A resource the bootstrap lists, in chunks (WI-8 TASK-405), served only when it belongs to the Feature.</summary>
    public async Task<ReadResult<ResourceRead>> ReadResourceAsync(Guid featureId, string kind, string resourceId, Guid? runId, int? offset, int? length, CancellationToken cancellationToken = default)
    {
        if (!FeatureReadRoutes.ResourceKinds.Contains(kind))
        {
            return ReadResult<ResourceRead>.Invalid($"kind must be one of {string.Join(", ", FeatureReadRoutes.ResourceKinds)}.");
        }

        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        var feature = await db.Features.AsNoTracking().Include(f => f.Project).Include(f => f.WorkItem)
            .FirstOrDefaultAsync(f => f.Id == featureId, cancellationToken);
        if (feature is null)
        {
            return ReadResult<ResourceRead>.NotFound(FeatureNotFound);
        }

        var agent = await ResolveAgent(db, feature, runId, cancellationToken);
        if (agent is null)
        {
            return ReadResult<ResourceRead>.NotFound(RunNotFound);
        }

        var resource = (await Resources(db, feature, agent, cancellationToken, kind))
            .FirstOrDefault(r => string.Equals(r.Id, resourceId, StringComparison.OrdinalIgnoreCase));
        if (resource is null)
        {
            return ReadResult<ResourceRead>.NotFound(ResourceNotFound);
        }

        var served = ServedText.For(resource.Content, null, token);
        if (!BudgetedChunk.TryRead(served, offset ?? 0, length, chunk => new ResourceRead(
                resource.Kind, resource.Id, resource.Name, chunk.Offset, chunk.Length, chunk.TotalLength, chunk.NextOffset, chunk.HasMore, chunk.Content), out var read, out var error))
        {
            return ReadResult<ResourceRead>.Invalid(error);
        }

        return ReadResult<ResourceRead>.Ok(read);
    }

    private static string ManifestPath(Guid featureId, Guid? runId, int offset)
    {
        var path = FeatureReadRoutes.Bootstrap(featureId, runId);
        return $"{path}{(path.Contains('?') ? '&' : '?')}manifestOffset={offset}";
    }

    /// <summary>
    /// With a run of this Feature, its agent or review agent (WI-8 D9); without one, the agent <c>/context</c> selects.
    /// Null when the run belongs to another Feature or does not exist.
    /// </summary>
    private static async Task<ResolvedAgent?> ResolveAgent(DevCraftDbContext db, Feature feature, Guid? runId, CancellationToken cancellationToken)
    {
        if (runId is { } id)
        {
            var run = await db.AgentRuns.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id && r.FeatureId == feature.Id, cancellationToken);
            if (run is null)
            {
                return null;
            }

            if (run.ReviewAgentId is not null)
            {
                return new ResolvedAgent(run, null, run.ReviewAgentId);
            }

            if (run.AgentId is not null)
            {
                return new ResolvedAgent(run, run.AgentId, null);
            }

            return new ResolvedAgent(run, AgentSelector.Find(db, feature.ProjectId, feature.Status)?.Id, null);
        }

        return new ResolvedAgent(null, AgentSelector.Find(db, feature.ProjectId, feature.Status)?.Id, null);
    }

    private static IEnumerable<(string Name, string? Content)> WorkItemFields(WorkItem item) =>
    [
        ("description", item.Description),
        ("acceptanceCriteria", item.AcceptanceCriteria),
        ("repoSteps", item.RepoSteps),
        ("dossier", item.Dossier),
    ];

    private static IEnumerable<(string Name, string? Content)> ProjectFields(Project project) =>
    [
        ("description", project.Description),
        ("architecture", project.Architecture),
        ("discovery", project.Discovery),
        ("theme", project.Theme),
        ("design", project.Design),
        ("standards", project.Standards),
        ("model", project.Model),
        ("governance", project.Governance),
    ];

    /// <summary>
    /// Every resource the Feature's agent may read, in manifest order: docs, Work Item and Project fields, then the
    /// library items linked to the Project or to the resolved agent. Governance is de-duplicated by name as
    /// <c>/context</c> does. With <paramref name="onlyKind"/>, only that kind is loaded.
    /// </summary>
    private static async Task<List<ContextResource>> Resources(DevCraftDbContext db, Feature feature, ResolvedAgent agent, CancellationToken cancellationToken, string? onlyKind = null)
    {
        bool Wants(string kind) => onlyKind is null || onlyKind == kind;
        var resources = new List<ContextResource>();
        if (Wants("doc"))
        {
            var docs = await db.FeatureDocs.AsNoTracking().Where(d => d.FeatureId == feature.Id)
                .OrderBy(d => d.Type).ThenBy(d => d.FileName)
                .Select(d => new { d.Id, d.Type, d.FileName, d.Contents }).ToListAsync(cancellationToken);
            resources.AddRange(docs.Select(d => new ContextResource("doc", d.Id.ToString(), d.Type == FileType.Attachment ? d.FileName ?? d.Type.ToString() : d.Type.ToString(), d.Contents)));
        }

        if (Wants("workitem"))
        {
            resources.AddRange(WorkItemFields(feature.WorkItem).Select(f => new ContextResource("workitem", f.Name, f.Name, f.Content)));
        }

        if (Wants("project"))
        {
            resources.AddRange(ProjectFields(feature.Project).Where(f => !string.IsNullOrEmpty(f.Content)).Select(f => new ContextResource("project", f.Name, f.Name, f.Content)));
        }

        var projectId = feature.ProjectId;
        if (Wants("standard"))
        {
            resources.AddRange((await db.ProjectStandards.Where(l => l.ProjectId == projectId).Select(l => new { l.Standard.Id, l.Standard.Name, l.Standard.Content }).ToListAsync(cancellationToken))
                .Select(s => new ContextResource("standard", s.Id.ToString(), s.Name, s.Content)));
        }

        if (Wants("architecture"))
        {
            resources.AddRange((await db.ProjectArchitectures.Where(l => l.ProjectId == projectId).Select(l => new { l.Architecture.Id, l.Architecture.Name, l.Architecture.Content }).ToListAsync(cancellationToken))
                .Select(s => new ContextResource("architecture", s.Id.ToString(), s.Name, s.Content)));
        }

        if (Wants("governance"))
        {
            var governance = await db.ProjectGovernance.Where(l => l.ProjectId == projectId).Select(l => new { l.Governance.Id, l.Governance.Name, l.Governance.Content }).ToListAsync(cancellationToken);
            if (agent.AgentId is { } agentId)
            {
                governance.AddRange(await db.AgentGovernance.Where(g => g.AgentId == agentId).Select(g => new { g.Governance.Id, g.Governance.Name, g.Governance.Content }).ToListAsync(cancellationToken));
            }

            if (agent.ReviewAgentId is { } reviewId)
            {
                governance.AddRange(await db.ReviewAgentGovernance.Where(g => g.ReviewAgentId == reviewId).Select(g => new { g.Governance.Id, g.Governance.Name, g.Governance.Content }).ToListAsync(cancellationToken));
            }

            resources.AddRange(governance.DistinctBy(g => g.Name).Select(g => new ContextResource("governance", g.Id.ToString(), g.Name, g.Content)));
        }

        if (Wants("skill"))
        {
            if (agent.AgentId is { } agentId)
            {
                resources.AddRange((await db.AgentSkills.Where(s => s.AgentId == agentId).Select(s => new { s.Skill.Id, s.Skill.Name, s.Skill.Content }).ToListAsync(cancellationToken))
                    .Select(s => new ContextResource("skill", s.Id.ToString(), s.Name, s.Content)));
            }

            if (agent.ReviewAgentId is { } reviewId)
            {
                resources.AddRange((await db.ReviewAgentSkills.Where(s => s.ReviewAgentId == reviewId).Select(s => new { s.Skill.Id, s.Skill.Name, s.Skill.Content }).ToListAsync(cancellationToken))
                    .Select(s => new ContextResource("skill", s.Id.ToString(), s.Name, s.Content)));
            }
        }

        return resources;
    }

    /// <summary>The handoff's path and summary (WI-8 TASK-507), for the run the bootstrap is for or the active run.</summary>
    private static async Task<HandoffLink> HandoffLinkFor(DevCraftDbContext db, Feature feature, AgentRun? run, Guid? runId, CancellationToken cancellationToken)
    {
        var plan = await new HandoffResolver(db).ResolveAsync(feature, run, cancellationToken);
        return new HandoffLink(FeatureReadRoutes.Handoff(feature.Id, runId), plan.Entries.Count, plan.BoundaryCertain, plan.ReturnInstructionId, plan.NewestLogId);
    }
}
