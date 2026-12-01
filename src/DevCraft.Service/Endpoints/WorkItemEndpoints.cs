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
        string? Dossier);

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
            return Results.Ok(list.Select(w => Summary(w, counts.GetValueOrDefault(w.Id))));
        });

        items.MapGet("/{id:guid}", async (Guid id, IDbContextFactory<DevCraftDbContext> factory) =>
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
                waitingForRepoGroup = item.InitPlan != null,
                projects = item.Projects.Select(p => new { p.ProjectId, p.Project.Name, p.Writes }),
                features = features.Select(f => new
                {
                    f.Id,
                    f.Name,
                    f.Status,
                    f.Branch,
                    f.PullRequestUrl,
                    project = f.Project.Name,
                    workingCopy = f.Repo is null ? null : Core.Automation.WorkingCopyAllocator.PathOf(f.Repo),
                }),
            });
        });

        items.MapPost("", async (WorkItemRequest body, IDbContextFactory<DevCraftDbContext> factory, EventHub events) =>
        {
            if (string.IsNullOrWhiteSpace(body.Name))
            {
                return ApiResults.Bad("A name is required.");
            }

            await using var db = await factory.CreateDbContextAsync();
            var item = new WorkItem();
            Apply(item, body);
            new WorkItemWorkflow(db, SystemClock.Instance).Create(item);
            events.Publish("workitem", item.Id);
            return Results.Created($"/api/workitems/{item.Id}", Summary(item, 0));
        });

        items.MapPut("/{id:guid}", async (Guid id, WorkItemRequest body, IDbContextFactory<DevCraftDbContext> factory, EventHub events) =>
        {
            await using var db = await factory.CreateDbContextAsync();
            var item = await db.WorkItems.FirstOrDefaultAsync(w => w.Id == id);
            if (item is null)
            {
                return ApiResults.NotFound("Work Item");
            }

            Apply(item, body);
            await db.SaveChangesAsync();
            events.Publish("workitem", id);
            return Results.Ok(Summary(item, 0));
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

    private static object Summary(WorkItem w, int featureCount) => new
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
    };
}
