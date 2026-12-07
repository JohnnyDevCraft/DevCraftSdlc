using DevCraft.Core.Api.Contracts;
using DevCraft.Core;
using DevCraft.Core.Automation;
using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using DevCraft.Core.Workflow;
using DevCraft.Service.Operations;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Service.Endpoints;

/// <summary>Features: board, detail, agent context, documents, log, images and operator actions (UI-6 to UI-17).</summary>
public static class FeatureEndpoints
{

    private static readonly HashSet<string> ImageTypes = new(StringComparer.OrdinalIgnoreCase) { ".png", ".jpg", ".jpeg", ".gif", ".webp" };
    private const long MaxImageBytes = 10 * 1024 * 1024;

    public static void Map(WebApplication app)
    {
        app.MapGet("/api/board", Board);

        var features = app.MapGroup("/api/features");
        features.MapGet("", async (IDbContextFactory<DevCraftDbContext> factory, Guid? workItemId, Guid? projectId) =>
        {
            await using var db = await factory.CreateDbContextAsync();
            var query = db.Features.AsNoTracking().Include(f => f.Project).Include(f => f.WorkItem).Include(f => f.Repo).ThenInclude(r => r!.RepoGroup).AsQueryable();
            if (workItemId is not null)
            {
                query = query.Where(f => f.WorkItemId == workItemId);
            }

            if (projectId is not null)
            {
                query = query.Where(f => f.ProjectId == projectId);
            }

            return Results.Ok((await query.ToListAsync()).Select(f => Card(f, null, false)));
        });

        features.MapGet("/{id:guid}", async (Guid id, IDbContextFactory<DevCraftDbContext> factory, TickCoordinator coordinator, AutomationOptions options) =>
        {
            await using var db = await factory.CreateDbContextAsync();
            var feature = await LoadFull(db, id);
            if (feature is null)
            {
                return ApiResults.NotFound("Feature");
            }

            // The same Run rule and tick report as the board, so detail offers Run exactly when the board does (WI-4 R3.9).
            var agents = await db.Agents.AsNoTracking().ToListAsync();
            return Results.Ok(new FeatureDetailResponse(
                Card(feature, coordinator.LastReport, agents, db, options),
                feature.RepoId is null && feature.WorkItem.InitPlan != null,
                feature.Description,
                feature.Docs.OrderBy(d => d.Type).ThenBy(d => d.FileName).Select(d => new FeatureDocView(d.Id, d.Type, d.FileName, d.Contents)).ToList(),
                AgentLogs(feature),
                await db.AgentRuns.AsNoTracking().Where(r => r.FeatureId == id).OrderByDescending(r => r.StartedAt).ToListAsync()));
        });

        features.MapGet("/{id:guid}/context", Context);

        features.MapGet("/{id:guid}/export", async (Guid id, IDbContextFactory<DevCraftDbContext> factory) =>
        {
            await using var db = await factory.CreateDbContextAsync();
            var feature = await LoadFull(db, id);
            if (feature is null)
            {
                return ApiResults.NotFound("Feature");
            }

            var text = new System.Text.StringBuilder($"# {feature.Name}\n\n{feature.Description}\n\n");
            foreach (var doc in feature.Docs.OrderBy(d => d.Type).ThenBy(d => d.FileName))
            {
                text.Append($"\n---\n\n<!-- {(doc.Type == FileType.Attachment ? doc.FileName : doc.Type.ToString())} -->\n\n{doc.Contents}\n");
            }

            return Results.Text(text.ToString(), "text/markdown");
        });

        features.MapPut("/{id:guid}/docs/{type}", async (Guid id, string type, ContentsRequest body, IDbContextFactory<DevCraftDbContext> factory, EventHub events) =>
        {
            if (!Enum.TryParse<FileType>(type, ignoreCase: true, out var fileType))
            {
                return ApiResults.Bad($"Unknown document type '{type}'.");
            }

            if (fileType == FileType.Attachment)
            {
                return ApiResults.Bad("Attachments copied from Version 1 are read-only.");
            }

            await using var db = await factory.CreateDbContextAsync();
            if (!await db.Features.AnyAsync(f => f.Id == id))
            {
                return ApiResults.NotFound("Feature");
            }

            var doc = await db.FeatureDocs.FirstOrDefaultAsync(d => d.FeatureId == id && d.Type == fileType);
            if (doc is null)
            {
                doc = new FeatureDoc { FeatureId = id, Type = fileType };
                db.FeatureDocs.Add(doc);
            }

            doc.Contents = body.Contents ?? "";
            await db.SaveChangesAsync();
            events.Publish("feature", id);
            return Results.Ok(new { doc.Id, doc.Type, doc.Contents });
        });

        features.MapPost("/{id:guid}/log", async (Guid id, CommentRequest body, FeatureOperations operations) =>
            ApiResults.From(await operations.CommentAsync(id, body.Comment, OperationContext.Operator)));

        features.MapPost("/{id:guid}/run", async (Guid id, FeatureOperations operations) =>
            ApiResults.From(await operations.RunAsync(id, OperationContext.Operator)));

        features.MapPost("/{id:guid}/unblock", async (Guid id, CommentRequest body, FeatureOperations operations) =>
            ApiResults.From(await operations.UnblockAsync(id, body.Comment, OperationContext.Operator)));

        features.MapPost("/{id:guid}/return", async (Guid id, CommentRequest body, FeatureOperations operations) =>
            ApiResults.From(await operations.ReturnAsync(id, body.Comment, OperationContext.Operator)));

        // Approval -> Complete; the merge check, the gate and run stopping live in the shared operation (D9, D18).
        features.MapPost("/{id:guid}/complete", async (Guid id, FeatureCompleteRequest body, FeatureOperations operations) =>
            ApiResults.From(await operations.CompleteAsync(id, body.Confirmed, OperationContext.Operator)));

        // Implementation -> Approval or Complete by hand (Req 23-25). Unconfirmed calls only answer with what applies.
        features.MapPost("/{id:guid}/move", async (Guid id, FeatureMoveRequest body, FeatureOperations operations) =>
            ApiResults.From(await operations.MoveAsync(id, body.Target, body.Confirmed, OperationContext.Operator)));

        features.MapPost("/{id:guid}/cancel", async (Guid id, TickCoordinator coordinator, EventHub events) =>
        {
            var result = await coordinator.WithEngineAsync((engine, db) =>
            {
                engine.StopRuns(id, null);
                return new FeatureWorkflow(db, SystemClock.Instance).Cancel(id);
            }, CancellationToken.None);
            events.Publish("feature", id);
            coordinator.Trigger();
            return ApiResults.From(result);
        });

        // Frees the Feature's working copy (AFC-10b); refused when work could be stranded.
        features.MapPost("/{id:guid}/release-copy", async (Guid id, TickCoordinator coordinator, EventHub events, IGitInspector git, AutomationOptions options) =>
        {
            var result = await coordinator.WithEngineAsync(
                (_, db) => new WorkingCopyRelease(db, git, options.BaseBranch, SystemClock.Instance).ReleaseCopy(id), CancellationToken.None);
            return Released(id, result, coordinator, events);
        });

        // Commits, pushes and switches the copy to the base branch, then frees it (AFC-10c).
        features.MapPost("/{id:guid}/make-safe-release", async (Guid id, TickCoordinator coordinator, EventHub events, IGitInspector git, AutomationOptions options) =>
        {
            var result = await coordinator.WithEngineAsync(
                (_, db) => new WorkingCopyRelease(db, git, options.BaseBranch, SystemClock.Instance).MakeSafeAndRelease(id), CancellationToken.None);
            return Released(id, result, coordinator, events);
        });

        features.MapPost("/{id:guid}/images", UploadImage).DisableAntiforgery();
    }

    private static IResult Released(Guid id, WorkflowResult result, TickCoordinator coordinator, EventHub events)
    {
        if (result.Ok)
        {
            events.Publish("feature", id);
            coordinator.Trigger();
        }

        return ApiResults.From(result);
    }

    private static async Task<IResult> Board(IDbContextFactory<DevCraftDbContext> factory, TickCoordinator coordinator, AutomationOptions options, bool? includeClosed)
    {
        await using var db = await factory.CreateDbContextAsync();
        var features = await db.Features.AsNoTracking()
            .Include(f => f.Project).Include(f => f.WorkItem).Include(f => f.Repo).ThenInclude(r => r!.RepoGroup)
            .ToListAsync();
        var agents = await db.Agents.AsNoTracking().ToListAsync();
        var report = coordinator.LastReport;
        var columns = FeatureLifecycle.BoardColumns
            .Where(s => includeClosed == true || FeatureLifecycle.IsOpen(s))
            .Select(status => new BoardColumn(
                status,
                features.Where(f => f.Status == status).OrderBy(f => f.StatusChangedAt)
                    .Select(f => Card(f, report, agents, db, options)).ToList()))
            .ToList();
        return Results.Ok(new BoardResponse(
            columns,
            report is null ? null : new BoardReport(report.At, report.DirtyCopies, report.Errors)));
    }

    /// <summary>
    /// A card with the Run rule and, for a blocked Feature, the blocked-state reason from the scheduler's own rules
    /// (WI-133 TASK-031). A blocked Feature waits for the operator's Run when Run would be accepted and nothing else will
    /// start a resolver.
    /// </summary>
    private static FeatureCard Card(Feature feature, TickReport? report, List<Agent> agents, DevCraftDbContext db, AutomationOptions options)
    {
        if (feature.Status != FeatureStatus.Blocked)
        {
            return Card(feature, report, WaitingForOperator(feature, agents));
        }

        var facts = BlockedState.Facts(db, feature, options.MaxBlockResolutionAttempts);
        var reason = BlockedState.Reason(facts);
        var waiting = BlockedState.RunRefusal(facts) is null
                      && reason is BlockedReason.WaitingForRun or BlockedReason.LimitReached or BlockedReason.AwaitingOperator;
        return Card(feature, report, waiting) with { BlockedReason = reason };
    }

    /// <summary>
    /// A step that waits for the operator's Run (UI-9, UI-16). A Feature with no working copy can be Run: the allocator
    /// gives it a copy only after Run is pressed (AFC-10), so requiring a copy here meant Run never appeared (WI-4 R3.4).
    /// </summary>
    private static bool WaitingForOperator(Feature feature, List<Agent> agents)
    {
        if (feature.IsActive || feature.RunRequested || !FeatureLifecycle.IsOpen(feature.Status)
            || feature.Status is FeatureStatus.Approval)
        {
            return false;
        }

        var agent = agents.FirstOrDefault(a => a.Status == feature.Status && a.ProjectId == feature.ProjectId)
                    ?? agents.FirstOrDefault(a => a.Status == feature.Status && a.ProjectId == null);
        if (agent is null)
        {
            return false;
        }

        return feature.WorkItem.AutomationLevel switch
        {
            AutomationLevel.None => true,
            AutomationLevel.Gated => agent.Gated,
            _ => false,
        };
    }

    private static FeatureCard Card(Feature f, TickReport? report, bool waitingForOperator) => new(
        f.Id,
        f.Name,
        f.Status,
        f.Branch,
        f.IsActive,
        f.RunRequested,
        f.PullRequestUrl,
        f.StatusChangedAt,
        f.StartDate,
        f.CompleteDate,
        new CardProject(f.Project.Id, f.Project.Name),
        new CardWorkItem(f.WorkItem.Id, f.WorkItem.Number, f.WorkItem.Name, f.WorkItem.AutomationLevel, f.WorkItem.TitleId, f.WorkItem.ExternalUrl),
        f.Repo is null ? null : WorkingCopyAllocator.PathOf(f.Repo),
        f.Repo?.RepoGroup?.Name,
        waitingForOperator,
        // Without a tick report, follow the allocator's rule: an idle None Feature waits for Run, not for a copy (WI-4 R3.9).
        report?.WaitingForCopy.Contains(f.Id)
            ?? (f.RepoId is null && FeatureLifecycle.IsOpen(f.Status)
                && (f.RunRequested || f.WorkItem.AutomationLevel != AutomationLevel.None)),
        report?.NoAgent.Contains(f.Id) ?? false,
        report?.WaitingForSlot.Contains(f.Id) ?? false);

    private static List<FeatureLogView> Logs(Feature feature) =>
        feature.Logs.OrderBy(l => l.LogDate).Select(l => new FeatureLogView(
            l.Id,
            l.Type,
            l.Status,
            l.Content,
            l.LogDate,
            l.AgentProcessId,
            l.Origin == LogAuthor.ManagerOrigin ? LogAuthor.Manager.DisplayName : l.Agent?.Name ?? l.ReviewAgent?.Name ?? "Operator",
            l.AgentId,
            l.ReviewAgentId,
            l.Origin)).ToList();

    /// <summary>
    /// The log as every caller reads it, because agents use both the detail and the context endpoint: remote text from
    /// DevCraft Manager is wrapped in the untrusted-input delimiter the prompt explains (security review finding 1; review 2
    /// finding 3). The UI and CLI unwrap it for display.
    /// </summary>
    private static List<FeatureLogView> AgentLogs(Feature feature) =>
        Logs(feature).Select(l => l.Origin == LogAuthor.ManagerOrigin ? l with { Content = RemoteInstructionText.Wrap(l.Content) } : l).ToList();

    private static Task<Feature?> LoadFull(DevCraftDbContext db, Guid id) =>
        db.Features.AsNoTracking()
            .Include(f => f.Project).Include(f => f.WorkItem).Include(f => f.Repo).ThenInclude(r => r!.RepoGroup)
            .Include(f => f.Docs).Include(f => f.Logs).ThenInclude(l => l.Agent)
            .Include(f => f.Logs).ThenInclude(l => l.ReviewAgent)
            .AsSplitQuery()
            .FirstOrDefaultAsync(f => f.Id == id);

    /// <summary>Everything an agent needs about a Feature (RG-11).</summary>
    private static async Task<IResult> Context(Guid id, IDbContextFactory<DevCraftDbContext> factory)
    {
        await using var db = await factory.CreateDbContextAsync();
        var feature = await LoadFull(db, id);
        if (feature is null)
        {
            return ApiResults.NotFound("Feature");
        }

        var project = feature.Project;
        var standards = await db.ProjectStandards.Where(l => l.ProjectId == project.Id).Select(l => new { l.Standard.Name, l.Standard.Content }).ToListAsync();
        var architectures = await db.ProjectArchitectures.Where(l => l.ProjectId == project.Id).Select(l => new { l.Architecture.Name, l.Architecture.Content }).ToListAsync();
        var projectGovernance = await db.ProjectGovernance.Where(l => l.ProjectId == project.Id).Select(l => new { l.Governance.Name, l.Governance.Content }).ToListAsync();
        var agent = AgentSelector.Find(db, feature.ProjectId, feature.Status);
        var skills = agent is null
            ? []
            : await db.AgentSkills.Where(s => s.AgentId == agent.Id).Select(s => new { s.Skill.Name, s.Skill.Content }).ToListAsync();
        var agentGovernance = agent is null
            ? []
            : await db.AgentGovernance.Where(g => g.AgentId == agent.Id).Select(g => new { g.Governance.Name, g.Governance.Content }).ToListAsync();
        var otherFeatures = await db.Features.AsNoTracking().Where(f => f.WorkItemId == feature.WorkItemId && f.Id != id)
            .Select(f => new { f.Id, f.Name, f.Status, project = f.Project.Name }).ToListAsync();

        return Results.Ok(new
        {
            feature = new { feature.Id, feature.Name, feature.Description, feature.Status, feature.Branch, feature.PullRequestUrl, workingCopy = feature.Repo is null ? null : WorkingCopyAllocator.PathOf(feature.Repo) },
            workItem = new
            {
                feature.WorkItem.Id,
                feature.WorkItem.Number,
                feature.WorkItem.TitleId,
                feature.WorkItem.Name,
                feature.WorkItem.Description,
                feature.WorkItem.RepoSteps,
                feature.WorkItem.AcceptanceCriteria,
                feature.WorkItem.Dossier,
                feature.WorkItem.System,
                feature.WorkItem.ExternalId,
                feature.WorkItem.ExternalUrl,
            },
            project = new
            {
                project.Id,
                project.Name,
                project.Description,
                project.RemoteRepoUrl,
                project.Architecture,
                project.Discovery,
                project.Theme,
                project.Design,
                project.Standards,
                project.Model,
                project.Governance,
            },
            docs = feature.Docs.OrderBy(d => d.Type).ThenBy(d => d.FileName).Select(d => new { d.Type, d.FileName, d.Contents }),
            logs = AgentLogs(feature),
            standards,
            architectures,
            governance = projectGovernance.Concat(agentGovernance).DistinctBy(g => g.Name),
            skills,
            otherFeatures,
        });
    }

    private static async Task<IResult> UploadImage(Guid id, HttpRequest request, IDbContextFactory<DevCraftDbContext> factory, ServiceEnvironment environment)
    {
        await using var db = await factory.CreateDbContextAsync();
        if (!await db.Features.AnyAsync(f => f.Id == id))
        {
            return ApiResults.NotFound("Feature");
        }

        if (!request.HasFormContentType)
        {
            return ApiResults.Bad("Send the image as multipart form data in a 'file' field.");
        }

        var form = await request.ReadFormAsync();
        var file = form.Files.GetFile("file");
        if (file is null || file.Length == 0)
        {
            return ApiResults.Bad("No file was uploaded.");
        }

        var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (!ImageTypes.Contains(extension))
        {
            return ApiResults.Bad("Only PNG, JPEG, GIF and WebP images are accepted.");
        }

        if (file.Length > MaxImageBytes)
        {
            return ApiResults.Bad("Images are limited to 10 MB.");
        }

        var folder = Path.Combine(environment.ImagesFolder, id.ToString());
        Directory.CreateDirectory(folder);
        var name = $"{DateTime.UtcNow:yyyyMMddHHmmss}-{Guid.NewGuid():N}{extension}";
        await using (var stream = File.Create(Path.Combine(folder, name)))
        {
            await file.CopyToAsync(stream);
        }

        var relative = $"images/{id}/{name}";
        var alt = Path.GetFileNameWithoutExtension(file.FileName).Replace("[", "").Replace("]", "");
        return Results.Ok(new { path = relative, markdown = $"![{alt}]({relative})" });
    }
}
