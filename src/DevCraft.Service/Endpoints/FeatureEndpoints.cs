using DevCraft.Core;
using DevCraft.Core.Automation;
using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using DevCraft.Core.Workflow;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Service.Endpoints;

/// <summary>Features: board, detail, agent context, documents, log, images and operator actions (UI-6 to UI-17).</summary>
public static class FeatureEndpoints
{
    public sealed record CompleteRequest(bool Confirmed);

    public sealed record MoveRequest(FeatureStatus? Target, bool Confirmed);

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

        features.MapGet("/{id:guid}", async (Guid id, IDbContextFactory<DevCraftDbContext> factory, TickCoordinator coordinator) =>
        {
            await using var db = await factory.CreateDbContextAsync();
            var feature = await LoadFull(db, id);
            if (feature is null)
            {
                return ApiResults.NotFound("Feature");
            }

            // The same Run rule and tick report as the board, so detail offers Run exactly when the board does (WI-4 R3.9).
            var agents = await db.Agents.AsNoTracking().ToListAsync();
            return Results.Ok(new
            {
                card = Card(feature, coordinator.LastReport, WaitingForOperator(feature, agents)),
                waitingForRepoGroup = feature.RepoId is null && feature.WorkItem.InitPlan != null,
                feature.Description,
                docs = feature.Docs.OrderBy(d => d.Type).ThenBy(d => d.FileName).Select(d => new { d.Id, d.Type, d.FileName, d.Contents }),
                logs = Logs(feature),
                runs = await db.AgentRuns.AsNoTracking().Where(r => r.FeatureId == id).OrderByDescending(r => r.StartedAt).ToListAsync(),
            });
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

        features.MapPost("/{id:guid}/log", (Guid id, CommentRequest body, Actions actions) =>
            string.IsNullOrWhiteSpace(body.Comment)
                ? Task.FromResult(ApiResults.Bad("Content is required."))
                : actions.Workflow(id, w => w.Comment(id, LogAuthor.Operator, body.Comment!)));

        features.MapPost("/{id:guid}/run", async (Guid id, IDbContextFactory<DevCraftDbContext> factory, EventHub events, TickCoordinator coordinator) =>
        {
            await using var db = await factory.CreateDbContextAsync();
            var feature = await db.Features.FirstOrDefaultAsync(f => f.Id == id);
            if (feature is null)
            {
                return ApiResults.NotFound("Feature");
            }

            if (feature.IsActive || !FeatureLifecycle.IsOpen(feature.Status) || feature.Status == FeatureStatus.Approval)
            {
                return ApiResults.From(WorkflowResult.Fail("This Feature is not waiting for the operator."));
            }

            feature.RunRequested = true;
            await db.SaveChangesAsync();
            events.Publish("feature", id);
            coordinator.Trigger();
            return ApiResults.From(WorkflowResult.Success);
        });

        features.MapPost("/{id:guid}/unblock", (Guid id, CommentRequest body, Actions actions) =>
            actions.Workflow(id, w => w.Unblock(id, body.Comment)));

        features.MapPost("/{id:guid}/return", (Guid id, CommentRequest body, Actions actions) =>
            actions.Workflow(id, w => w.ReturnToImplementation(id, body.Comment ?? "")));

        // Approval -> Complete. The merge check runs before the gate; every call that changes state runs inside it, stops the
        // Feature's runs (a review may be working in its copy) and clears the run request first (D9, D18).
        features.MapPost("/{id:guid}/complete", async (Guid id, CompleteRequest body, IDbContextFactory<DevCraftDbContext> factory, PullRequestService prs,
            TickCoordinator coordinator, EventHub events) =>
        {
            await using var db = await factory.CreateDbContextAsync();
            var feature = await db.Features.Include(f => f.Repo).ThenInclude(r => r!.RepoGroup).FirstOrDefaultAsync(f => f.Id == id);
            if (feature is null)
            {
                return ApiResults.NotFound("Feature");
            }

            var merged = await MergedAsync(feature, body.Confirmed, prs);
            if (!merged && !body.Confirmed)
            {
                return ApiResults.From(new FeatureWorkflow(db, SystemClock.Instance).CompleteFromApproval(id, merged, confirmed: false));
            }

            var result = await coordinator.WithEngineAsync((engine, gated) =>
            {
                if (gated.Features.AsNoTracking().FirstOrDefault(f => f.Id == id)?.Status != FeatureStatus.Approval)
                {
                    return WorkflowResult.Fail("The Feature is no longer in Approval; refresh the board.");
                }

                Settle(engine, gated, id);
                return new FeatureWorkflow(gated, SystemClock.Instance).CompleteFromApproval(id, merged, body.Confirmed);
            }, CancellationToken.None);
            return Released(id, result, coordinator, events);
        });

        // Implementation -> Approval or Complete by hand (Req 23-25). Unconfirmed calls only answer with what applies.
        features.MapPost("/{id:guid}/move", async (Guid id, MoveRequest body, IDbContextFactory<DevCraftDbContext> factory, PullRequestService prs,
            TickCoordinator coordinator, EventHub events) =>
        {
            await using var db = await factory.CreateDbContextAsync();
            var feature = await db.Features.Include(f => f.Repo).ThenInclude(r => r!.RepoGroup).FirstOrDefaultAsync(f => f.Id == id);
            if (feature is null)
            {
                return ApiResults.NotFound("Feature");
            }

            var target = body.Target ?? FeatureStatus.Implementation;
            var merged = target == FeatureStatus.Complete && await MergedAsync(feature, body.Confirmed, prs);
            var busy = feature.RunRequested || await db.AgentRuns.AnyAsync(r => r.FeatureId == id && r.EndedAt == null);
            if (!body.Confirmed)
            {
                return ApiResults.From(new FeatureWorkflow(db, SystemClock.Instance).ManualMove(id, target, merged, busy, confirmed: false));
            }

            var result = await coordinator.WithEngineAsync((engine, gated) =>
            {
                var workflow = new FeatureWorkflow(gated, SystemClock.Instance);
                // Re-checked inside the gate: a stale request or a bad target fails before any run is stopped.
                var check = workflow.ManualMove(id, target, merged, busy, confirmed: false);
                if (check.Warning is null)
                {
                    return check;
                }

                Settle(engine, gated, id);
                return workflow.ManualMove(id, target, merged, busy, confirmed: true);
            }, CancellationToken.None);
            return Released(id, result, coordinator, events);
        });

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

    private static async Task<bool> MergedAsync(Feature feature, bool confirmed, PullRequestService prs)
    {
        if (string.IsNullOrWhiteSpace(feature.PullRequestUrl) || confirmed)
        {
            return false;
        }

        var directory = feature.Repo is null ? Path.GetTempPath() : WorkingCopyAllocator.PathOf(feature.Repo);
        return await prs.IsMergedAsync(Directory.Exists(directory) ? directory : Path.GetTempPath(), feature.PullRequestUrl!);
    }

    /// <summary>Stops every open run of the Feature through the engine and clears its run request, before a status change.</summary>
    private static void Settle(AutomationEngine engine, DevCraftDbContext db, Guid featureId)
    {
        engine.StopRuns(featureId, null);
        db.Features.Single(f => f.Id == featureId).RunRequested = false;
        db.SaveChanges();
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

    private static async Task<IResult> Board(IDbContextFactory<DevCraftDbContext> factory, TickCoordinator coordinator, bool? includeClosed)
    {
        await using var db = await factory.CreateDbContextAsync();
        var features = await db.Features.AsNoTracking()
            .Include(f => f.Project).Include(f => f.WorkItem).Include(f => f.Repo).ThenInclude(r => r!.RepoGroup)
            .ToListAsync();
        var agents = await db.Agents.AsNoTracking().ToListAsync();
        var report = coordinator.LastReport;
        var columns = FeatureLifecycle.BoardColumns
            .Where(s => includeClosed == true || FeatureLifecycle.IsOpen(s))
            .Select(status => new
            {
                status,
                cards = features.Where(f => f.Status == status).OrderBy(f => f.StatusChangedAt)
                    .Select(f => Card(f, report, WaitingForOperator(f, agents))),
            });
        return Results.Ok(new
        {
            columns,
            report = report is null ? null : new { report.At, report.DirtyCopies, report.Errors },
        });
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
            AutomationLevel.None => feature.Status != FeatureStatus.Blocked,
            AutomationLevel.Gated => agent.Gated,
            _ => false,
        };
    }

    private static object Card(Feature f, TickReport? report, bool waitingForOperator) => new
    {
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
        project = new { f.Project.Id, f.Project.Name },
        workItem = new { f.WorkItem.Id, f.WorkItem.Number, f.WorkItem.Name, f.WorkItem.AutomationLevel, f.WorkItem.TitleId, f.WorkItem.ExternalUrl },
        workingCopy = f.Repo is null ? null : WorkingCopyAllocator.PathOf(f.Repo),
        repoGroup = f.Repo?.RepoGroup?.Name,
        waitingForOperator,
        // Without a tick report, follow the allocator's rule: an idle None Feature waits for Run, not for a copy (WI-4 R3.9).
        waitingForCopy = report?.WaitingForCopy.Contains(f.Id)
                         ?? (f.RepoId is null && FeatureLifecycle.IsOpen(f.Status)
                             && (f.RunRequested || f.WorkItem.AutomationLevel != AutomationLevel.None)),
        noAgent = report?.NoAgent.Contains(f.Id) ?? false,
        waitingForSlot = report?.WaitingForSlot.Contains(f.Id) ?? false,
    };

    private static IEnumerable<object> Logs(Feature feature) =>
        feature.Logs.OrderBy(l => l.LogDate).Select(l => new
        {
            l.Id,
            l.Type,
            l.Status,
            l.Content,
            l.LogDate,
            l.AgentProcessId,
            author = l.Agent?.Name ?? l.ReviewAgent?.Name ?? "Operator",
            l.AgentId,
            l.ReviewAgentId,
        });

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
            logs = Logs(feature),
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

    /// <summary>Runs a workflow call, then notifies the board and wakes the loop.</summary>
    public sealed class Actions(IDbContextFactory<DevCraftDbContext> factory, EventHub events, TickCoordinator coordinator)
    {
        public async Task<IResult> Workflow(Guid featureId, Func<FeatureWorkflow, WorkflowResult> action)
        {
            await using var db = await factory.CreateDbContextAsync();
            if (!await db.Features.AnyAsync(f => f.Id == featureId))
            {
                return ApiResults.NotFound("Feature");
            }

            var result = action(new FeatureWorkflow(db, SystemClock.Instance));
            if (result.Ok)
            {
                events.Publish("feature", featureId);
                coordinator.Trigger();
            }

            return ApiResults.From(result);
        }
    }
}
