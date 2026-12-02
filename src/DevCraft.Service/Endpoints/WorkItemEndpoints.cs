using DevCraft.Core;
using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using DevCraft.Core.Workflow;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Service.Endpoints;

/// <summary>Work Items (WI-1 to WI-11, CL-028, CL-032).</summary>
public static class WorkItemEndpoints
{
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
        IReadOnlyList<ProjectLinkRequest>? Projects = null,
        bool ConfirmProjects = false);

    public sealed record ProjectLinkBody(Guid ProjectId, bool Writes, bool Confirm = false);

    public sealed record ProjectWritesBody(bool Writes, bool Confirm = false);

    public sealed record ImportRequest(string? Reference);

    public sealed record ImportUrlRequest(WorkItemSystem? System, string? Url, Guid AgentSystemId, Guid ModelId, Guid? ThinkingLevelId);

    public static void Map(WebApplication app)
    {
        var items = app.MapGroup("/api/workitems");

        items.MapGet("", async (IDbContextFactory<DevCraftDbContext> factory) =>
        {
            await using var db = await factory.CreateDbContextAsync();
            var list = await db.WorkItems.AsNoTracking().OrderByDescending(w => w.Number).ToListAsync();
            var counts = await db.Features.GroupBy(f => f.WorkItemId).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Count);
            var runs = (await OpenRuns(db, null)).ToLookup(r => r.WorkItemId);
            return Results.Ok(list.Select(w => Summary(w, counts.GetValueOrDefault(w.Id), runs[w.Id].ToList())));
        });

        items.MapGet("/{id:guid}", async (Guid id, IDbContextFactory<DevCraftDbContext> factory, TickCoordinator coordinator) =>
        {
            await using var db = await factory.CreateDbContextAsync();
            var item = await db.WorkItems.AsNoTracking().Include(w => w.Projects).ThenInclude(p => p.Project).FirstOrDefaultAsync(w => w.Id == id);
            if (item is null)
            {
                return ApiResults.NotFound("Work Item");
            }

            var features = await db.Features.AsNoTracking().Include(f => f.Project).Include(f => f.Repo).ThenInclude(r => r!.RepoGroup)
                .Where(f => f.WorkItemId == id)
                .ToListAsync();
            var runs = await OpenRuns(db, id);
            var running = runs.Where(r => r.FeatureId != null).Select(r => r.FeatureId!.Value).ToHashSet();
            var waitReasons = item.InitPlan != null && coordinator.LastReport?.WaitReasons.TryGetValue(id, out var reasons) == true
                ? reasons.Select(r => new { r.ProjectId, r.ProjectName, r.GroupName, r.Path, reason = r.Reason.ToString(), r.Message }).ToList<object>()
                : new List<object>();
            return Results.Ok(new
            {
                item.Id,
                item.Number,
                displayNumber = item.DisplayNumber,
                item.TitleId,
                item.Name,
                item.Description,
                item.RepoSteps,
                item.AcceptanceCriteria,
                item.Dossier,
                item.System,
                item.ExternalId,
                item.ExternalUrl,
                item.Status,
                item.AutomationLevel,
                item.DateCreated,
                item.DateCompleted,
                item.LastError,
                item.LastErrorAt,
                item.LastErrorDismissed,
                waitingForRepoGroup = item.InitPlan != null,
                initRunning = runs.Any(r => r.FeatureId == null && r.Kind == AgentRunKind.WorkInit),
                initFailure = Core.Automation.WorkInitFailure.Last(db, item) is { } failure
                    ? new { failure.RunId, failure.AuthRequired, failure.Interactive }
                    : null,
                activeRunLabel = ActiveRunLabel(runs),
                activeRuns = runs.Select(r => new { r.Id, kind = r.Kind.ToString(), r.StartedAt, r.FeatureId, r.FeatureName }),
                waitReasons,
                projects = item.Projects.OrderBy(p => p.Project.Name)
                    .Select(p => new { p.ProjectId, p.Project.Name, p.Writes, addedBy = p.AddedBy.ToString(), p.ChangedByAgent }),
                features = features.Select(f => new
                {
                    f.Id,
                    f.Name,
                    f.Status,
                    f.Branch,
                    f.PullRequestUrl,
                    project = f.Project.Name,
                    repoGroup = f.Repo?.RepoGroup?.Name,
                    workingCopy = f.Repo is null ? null : Core.Automation.WorkingCopyAllocator.PathOf(f.Repo),
                    running = running.Contains(f.Id),
                }),
            });
        });

        // Hides the error shown on work item detail, only when it is still the current one (WI-4 R2.2, R2.3).
        items.MapPost("/{id:guid}/dismiss-error", async (Guid id, DismissErrorRequest body, IDbContextFactory<DevCraftDbContext> factory, EventHub events) =>
        {
            await using var db = await factory.CreateDbContextAsync();
            var item = await db.WorkItems.FirstOrDefaultAsync(w => w.Id == id);
            if (item is null)
            {
                return ApiResults.NotFound("Work Item");
            }

            if (item.LastError is null)
            {
                return Results.Conflict(new { ok = false, error = "There is no error to dismiss." });
            }

            var errorAt = body.ErrorAt is { } at ? WorkItem.TruncateToMicroseconds(at) : (DateTime?)null;
            if (errorAt?.Ticks != item.LastErrorAt?.Ticks)
            {
                return Results.Conflict(new { ok = false, error = "A newer error has been raised. Reload to see it." });
            }

            item.DismissError(SystemClock.Instance.UtcNow);
            await db.SaveChangesAsync();
            events.Publish("workitem", id);
            return Results.Ok(new { ok = true });
        });

        items.MapPost("", async (WorkItemRequest body, IDbContextFactory<DevCraftDbContext> factory, EventHub events) =>
        {
            if (string.IsNullOrWhiteSpace(body.Name))
            {
                return ApiResults.Bad("A name is required.");
            }

            await using var db = await factory.CreateDbContextAsync();
            var links = new WorkItemProjectWorkflow(db, SystemClock.Instance);
            if (body.Projects is { Count: > 0 })
            {
                var invalid = links.Validate(body.Projects);
                if (!invalid.Ok)
                {
                    return ApiResults.Bad(invalid.Error!);
                }
            }

            var item = new WorkItem();
            Apply(item, body);
            new WorkItemWorkflow(db, SystemClock.Instance).Create(item);
            if (body.Projects is { Count: > 0 })
            {
                links.Replace(item.Id, body.Projects, confirm: true);
            }

            events.Publish("workitem", item.Id);
            return Results.Created($"/api/workitems/{item.Id}", Summary(item, 0, Array.Empty<OpenRun>()));
        });

        items.MapPut("/{id:guid}", async (Guid id, WorkItemRequest body, IDbContextFactory<DevCraftDbContext> factory, EventHub events, TickCoordinator coordinator) =>
        {
            await using var db = await factory.CreateDbContextAsync();
            var item = await db.WorkItems.FirstOrDefaultAsync(w => w.Id == id);
            if (item is null)
            {
                return ApiResults.NotFound("Work Item");
            }

            // The Project list first: a refusal or a needed confirmation leaves the other fields unsaved too.
            if (body.Projects is not null)
            {
                var linked = new WorkItemProjectWorkflow(db, SystemClock.Instance).Replace(id, body.Projects, body.ConfirmProjects);
                if (!linked.Ok)
                {
                    return ApiResults.From(linked);
                }

                coordinator.Trigger();
            }

            Apply(item, body);
            await db.SaveChangesAsync();
            events.Publish("workitem", id);
            return Results.Ok(Summary(item, 0, Array.Empty<OpenRun>()));
        });

        items.MapPost("/{id:guid}/projects", async (Guid id, ProjectLinkBody body, IDbContextFactory<DevCraftDbContext> factory, EventHub events, TickCoordinator coordinator) =>
        {
            await using var db = await factory.CreateDbContextAsync();
            return Linked(id, new WorkItemProjectWorkflow(db, SystemClock.Instance).Add(id, body.ProjectId, body.Writes, body.Confirm), events, coordinator);
        });

        items.MapPut("/{id:guid}/projects/{projectId:guid}", async (Guid id, Guid projectId, ProjectWritesBody body, IDbContextFactory<DevCraftDbContext> factory, EventHub events, TickCoordinator coordinator) =>
        {
            await using var db = await factory.CreateDbContextAsync();
            return Linked(id, new WorkItemProjectWorkflow(db, SystemClock.Instance).SetWrites(id, projectId, body.Writes, body.Confirm), events, coordinator);
        });

        items.MapDelete("/{id:guid}/projects/{projectId:guid}", async (Guid id, Guid projectId, bool? confirm, IDbContextFactory<DevCraftDbContext> factory, EventHub events, TickCoordinator coordinator) =>
        {
            await using var db = await factory.CreateDbContextAsync();
            return Linked(id, new WorkItemProjectWorkflow(db, SystemClock.Instance).Remove(id, projectId, confirm == true), events, coordinator);
        });

        items.MapPost("/{id:guid}/ready", async (Guid id, IDbContextFactory<DevCraftDbContext> factory, EventHub events, TickCoordinator coordinator) =>
        {
            await using var db = await factory.CreateDbContextAsync();
            var result = new WorkItemWorkflow(db, SystemClock.Instance).MarkReady(id);
            if (result.Ok)
            {
                events.Publish("workitem", id);
                coordinator.Trigger();
            }

            return ApiResults.From(result);
        });

        items.MapPost("/{id:guid}/rerun-init", async (Guid id, IDbContextFactory<DevCraftDbContext> factory, EventHub events, TickCoordinator coordinator) =>
        {
            await using var db = await factory.CreateDbContextAsync();
            var result = new WorkItemWorkflow(db, SystemClock.Instance).RerunInit(id);
            if (result.Ok)
            {
                events.Publish("workitem", id);
                coordinator.Trigger();
            }

            return ApiResults.From(result);
        });

        items.MapPost("/{id:guid}/cancel", async (Guid id, TickCoordinator coordinator, EventHub events) =>
        {
            var result = await coordinator.WithEngineAsync((engine, db) =>
            {
                engine.StopRuns(null, id);
                return new WorkItemWorkflow(db, SystemClock.Instance).Cancel(id);
            }, CancellationToken.None);
            events.Publish("workitem", id);
            coordinator.Trigger();
            return ApiResults.From(result);
        });

        items.MapPost("/import-url", async (ImportUrlRequest body, TickCoordinator coordinator, EventHub events) =>
        {
            if (body.System is null)
            {
                return ApiResults.Bad("Choose ADO, Jira or Trello.");
            }

            if (!Uri.TryCreate(body.Url?.Trim(), UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                return ApiResults.Bad("Enter the Work Item's http or https URL.");
            }

            var result = await coordinator.WithEngineAsync(
                (engine, _) => engine.StartImportFromUrl(body.System.Value, uri.ToString(), body.AgentSystemId, body.ModelId, body.ThinkingLevelId),
                CancellationToken.None);
            if (!result.Ok)
            {
                return Results.Conflict(new { ok = false, error = result.Error });
            }

            events.Publish("workitem", result.WorkItemId);
            return Results.Ok(new { workItemId = result.WorkItemId, runId = result.RunId });
        });

        items.MapPost("/{id:guid}/import", async (Guid id, ImportRequest body, TickCoordinator coordinator, EventHub events) =>
        {
            if (string.IsNullOrWhiteSpace(body.Reference))
            {
                return ApiResults.Bad("Paste the tracker item's URL or ID.");
            }

            var result = await coordinator.WithEngineAsync((engine, _) => engine.StartImport(id, body.Reference!.Trim()), CancellationToken.None);
            events.Publish("workitem", id);
            return ApiResults.From(result);
        });

        MapInteractiveInit(items);
    }

    /// <summary>Opens WorkItem Init in the operator's default terminal, with the unattended run's prompt.</summary>
    private static void MapInteractiveInit(RouteGroupBuilder items) =>
        items.MapPost("/{id:guid}/init-interactive", async (Guid id, EventHub events, TickCoordinator coordinator) =>
        {
            var result = await coordinator.WithEngineAsync((engine, _) => engine.StartWorkInitInteractive(id), CancellationToken.None);
            if (result.Ok)
            {
                events.Publish("workitem", id);
            }

            return ApiResults.From(result);
        });

    /// <summary>A Project list change may rerun Init or create Features, so the loop runs soon after (CL-007, CL-009).</summary>
    private static IResult Linked(Guid id, WorkflowResult result, EventHub events, TickCoordinator coordinator)
    {
        if (result.Ok)
        {
            events.Publish("workitem", id);
            events.Publish("feature");
            coordinator.Trigger();
        }

        return ApiResults.From(result);
    }

    private static void Apply(WorkItem item, WorkItemRequest body)
    {
        item.Name = string.IsNullOrWhiteSpace(body.Name) ? item.Name : body.Name.Trim();
        item.Description = body.Description ?? item.Description;
        item.RepoSteps = body.RepoSteps ?? item.RepoSteps;
        item.AcceptanceCriteria = body.AcceptanceCriteria ?? item.AcceptanceCriteria;
        item.Dossier = body.Dossier ?? item.Dossier;
        item.System = body.System ?? item.System;
        item.ExternalId = body.ExternalId ?? item.ExternalId;
        item.ExternalUrl = body.ExternalUrl ?? item.ExternalUrl;
        item.AutomationLevel = body.AutomationLevel ?? item.AutomationLevel;
    }

    private sealed record OpenRun(Guid Id, Guid WorkItemId, Guid? FeatureId, string? FeatureName, AgentRunKind Kind, DateTime StartedAt);

    /// <summary>Open agent runs on Work Items and on their Features (CL-006), for one Work Item or all.</summary>
    private static async Task<List<OpenRun>> OpenRuns(DevCraftDbContext db, Guid? workItemId)
    {
        var runs = await db.AgentRuns.AsNoTracking()
            .Where(r => r.EndedAt == null)
            .Select(r => new
            {
                r.Id,
                WorkItemId = r.WorkItemId ?? (r.Feature == null ? (Guid?)null : r.Feature.WorkItemId),
                r.FeatureId,
                FeatureName = r.Feature == null ? null : r.Feature.Name,
                r.Kind,
                r.StartedAt,
            })
            .ToListAsync();
        return runs.Where(r => r.WorkItemId != null && (workItemId == null || r.WorkItemId == workItemId))
            .Select(r => new OpenRun(r.Id, r.WorkItemId!.Value, r.FeatureId, r.FeatureName, r.Kind, r.StartedAt))
            .OrderBy(r => r.StartedAt)
            .ToList();
    }

    /// <summary>The badge beside a Work Item's status, for example "WorkItem Init running" or "2 Feature agents running".</summary>
    private static string? ActiveRunLabel(IReadOnlyCollection<OpenRun> runs)
    {
        var parts = runs.Where(r => r.FeatureId == null)
            .Select(r => r.Kind switch
            {
                AgentRunKind.WorkInit => "WorkItem Init running",
                AgentRunKind.Import => "Import running",
                _ => r.Kind + " running",
            })
            .Distinct()
            .ToList();
        var featureRuns = runs.Count(r => r.FeatureId != null);
        if (featureRuns > 0)
        {
            parts.Add(featureRuns == 1 ? "1 Feature agent running" : $"{featureRuns} Feature agents running");
        }

        return parts.Count == 0 ? null : string.Join(", ", parts);
    }

    private static object Summary(WorkItem w, int featureCount, IReadOnlyCollection<OpenRun> runs) => new
    {
        w.Id,
        w.Number,
        displayNumber = w.DisplayNumber,
        w.TitleId,
        w.Name,
        w.System,
        w.ExternalId,
        w.ExternalUrl,
        w.Status,
        w.AutomationLevel,
        w.DateCreated,
        w.DateCompleted,
        w.LastError,
        featureCount,
        activeRunCount = runs.Count,
        activeRunLabel = ActiveRunLabel(runs),
    };
}
