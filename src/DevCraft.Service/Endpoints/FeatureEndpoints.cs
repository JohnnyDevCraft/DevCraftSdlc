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
        features.MapGet("", async (IDbContextFactory<DevCraftDbContext> factory, DevCraft.Core.Git.ILocalGit localGit, Guid? workItemId, Guid? projectId) =>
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

            return Results.Ok((await query.ToListAsync()).Select(f => Local(Card(f, null, false), f, localGit)));
        });

        features.MapGet("/{id:guid}", async (Guid id, IDbContextFactory<DevCraftDbContext> factory, TickCoordinator coordinator, AutomationOptions options, DevCraft.Core.Git.ILocalGit localGit, AutoMergeViews merges) =>
        {
            await using var db = await factory.CreateDbContextAsync();
            var feature = await LoadFull(db, id);
            if (feature is null)
            {
                return ApiResults.NotFound("Feature");
            }

            // The same Run rule and tick report as the board, so detail offers Run exactly when the board does (WI-4 R3.9).
            var agents = await db.Agents.AsNoTracking().ToListAsync();
            var merge = merges.For(db, feature);
            return Results.Ok(new FeatureDetailResponse(
                Card(feature, coordinator.LastReport, agents, db, options, localGit) with { AutoMerge = merge?.View },
                feature.RepoId is null && feature.WorkItem.InitPlan != null,
                feature.Description,
                feature.Docs.OrderBy(d => d.Type).ThenBy(d => d.FileName).Select(d => new FeatureDocView(d.Id, d.Type, d.FileName, d.Contents)).ToList(),
                AgentLogs(feature),
                await db.AgentRuns.AsNoTracking().Where(r => r.FeatureId == id).OrderByDescending(r => r.StartedAt).ToListAsync(),
                merge?.Reasons,
                ValidationView.Of(db, feature, DateTime.UtcNow)));
        });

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
            // WI-132 R5.3: never echo the contents; a large document would make a successful write look oversized.
            return Results.Ok(new DocSavedResponse(doc.Id, doc.Type, doc.Contents.Length, DevCraft.Core.Retrieval.ContentRevision.Of(doc.Contents)));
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

        // Merge Locally (WI-143 R10): the operator's local merge of a local-only Feature; unconfirmed calls preview (409).
        features.MapPost("/{id:guid}/merge-locally", async (Guid id, MergeLocallyRequest body, FeatureOperations operations) =>
            MergeLocallyResults.From(await operations.MergeLocallyAsync(id, body.Confirmed, body.ExpectedCommit, OperationContext.Operator)));

        features.MapPost("/{id:guid}/merge-locally/recheck", async (Guid id, FeatureOperations operations) =>
            MergeLocallyResults.From(await operations.RecheckLocalMergeAsync(id, OperationContext.Operator)));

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

    private static async Task<IResult> Board(IDbContextFactory<DevCraftDbContext> factory, TickCoordinator coordinator, AutomationOptions options, DevCraft.Core.Git.ILocalGit localGit, AutoMergeViews merges, bool? includeClosed)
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
                    .Select(f => Card(f, report, agents, db, options, localGit) with { AutoMerge = merges.For(db, f)?.View }).ToList()))
            .ToList();
        return Results.Ok(new BoardResponse(
            columns,
            report is null ? null : new BoardReport(report.At, report.DirtyCopies, report.Errors)));
    }

    /// <summary>A card with the shared Run rule and blocked-state reason (<see cref="FeatureRunWait"/>).</summary>
    private static FeatureCard Card(Feature feature, TickReport? report, List<Agent> agents, DevCraftDbContext db, AutomationOptions options,
        DevCraft.Core.Git.ILocalGit localGit)
    {
        var (waiting, reason) = FeatureRunWait.For(feature, agents, db, options.MaxBlockResolutionAttempts);
        var card = Local(Card(feature, report, waiting), feature, localGit, db, options);
        return reason is null ? card : card with { BlockedReason = reason };
    }

    /// <summary>The local-only label and merge state (WI-143 R8.4, R9.1).</summary>
    private static FeatureCard Local(FeatureCard card, Feature feature, DevCraft.Core.Git.ILocalGit localGit) =>
        card with { LocalOnly = DevCraft.Core.Git.LocalOnlyProbe.IsLocalOnly(feature, localGit, DevCraft.Core.Git.RemoteDisplayCache.Shared), LocalMergeStatus = feature.LocalMergeStatus };

    /// <summary>The local-only label plus the one Merge Locally flag both clients read (WI-143 R10.10).</summary>
    private static FeatureCard Local(FeatureCard card, Feature feature, DevCraft.Core.Git.ILocalGit localGit, DevCraftDbContext db, AutomationOptions options)
    {
        var (localOnly, eligibility) = LocalMergeFlags.Read(feature, localGit, db, options);
        return card with
        {
            LocalOnly = localOnly,
            LocalMergeStatus = feature.LocalMergeStatus,
            CanMergeLocally = eligibility?.CanMerge ?? false,
            MergeLocallyReason = eligibility?.Reason,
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
            LogAuthor.NameOf(l.Origin, l.Agent?.Name, l.ReviewAgent?.Name),
            l.AgentId,
            l.ReviewAgentId,
            l.Origin,
            l.Iteration,
            l.ResolvedAt,
            l.ResolvedBy,
            l.ResolutionNote)).ToList();

    /// <summary>
    /// The log as every caller reads it, because agents may read the detail endpoint too: remote text from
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
