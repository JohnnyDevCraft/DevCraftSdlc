using DevCraft.Core;
using DevCraft.Core.Automation;
using DevCraft.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Service.Endpoints;

/// <summary>Callbacks agents use to report on their run (AU-3, AU-4, AU-9, AU-12, WI-4, WI-7).</summary>
public static class RunEndpoints
{
    public sealed record ImplementationRequest(string? PrTitle, string? PrDescription, string? Branch);

    public sealed record WorkInitRequest(
        string? Dossier,
        string? Description,
        string? ReproSteps,
        string? AcceptanceCriteria,
        List<WorkInitProject>? Projects,
        List<WorkInitFeature>? Features);

    public sealed record FailRequest(string? Reason, bool? AuthRequired = null);

    public static void Map(WebApplication app)
    {
        var runs = app.MapGroup("/api/runs");

        runs.MapGet("/{id:guid}", async (Guid id, IDbContextFactory<DevCraftDbContext> factory) =>
        {
            await using var db = await factory.CreateDbContextAsync();
            var run = await db.AgentRuns.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id);
            return run is null ? ApiResults.NotFound("Run") : Results.Ok(run);
        });

        runs.MapGet("", async (IDbContextFactory<DevCraftDbContext> factory, bool? open) =>
        {
            await using var db = await factory.CreateDbContextAsync();
            var query = db.AgentRuns.AsNoTracking();
            if (open == true)
            {
                query = query.Where(r => r.EndedAt == null);
            }

            return Results.Ok(await query.OrderByDescending(r => r.StartedAt).Take(200).ToListAsync());
        });

        runs.MapPost("/{id:guid}/complete", (Guid id, CommentRequest body, Reporter reporter) =>
            reporter.Run(r => r.Complete(id, body.Comment)));

        runs.MapPost("/{id:guid}/complete-implementation", (Guid id, ImplementationRequest body, Reporter reporter) =>
            reporter.Run(r => r.CompleteImplementation(id, body.PrTitle ?? "", body.PrDescription ?? "", body.Branch)));

        runs.MapPost("/{id:guid}/block", (Guid id, CommentRequest body, Reporter reporter) =>
            string.IsNullOrWhiteSpace(body.Comment) ? Task.FromResult(ApiResults.Bad("A comment is required.")) : reporter.Run(r => r.Block(id, body.Comment!)));

        runs.MapPost("/{id:guid}/comment", (Guid id, CommentRequest body, Reporter reporter) =>
            string.IsNullOrWhiteSpace(body.Comment) ? Task.FromResult(ApiResults.Bad("A comment is required.")) : reporter.Run(r => r.Comment(id, body.Comment!)));

        runs.MapPost("/{id:guid}/unblock", (Guid id, CommentRequest body, Reporter reporter) =>
            reporter.Run(r => r.Unblock(id, body.Comment ?? "Resolved by the Blocked agent.")));

        runs.MapPost("/{id:guid}/work-init", (Guid id, WorkInitRequest body, Reporter reporter) =>
            reporter.Run(r => r.CompleteWorkInit(id, new WorkInitResult(
                body.Dossier, body.Description, body.ReproSteps, body.AcceptanceCriteria, body.Projects ?? [], body.Features ?? []))));

        runs.MapPost("/{id:guid}/import", (Guid id, ImportResult body, Reporter reporter) =>
            reporter.Run(r => r.CompleteImport(id, body)));

        runs.MapPost("/{id:guid}/fail", (Guid id, FailRequest body, Reporter reporter) =>
            reporter.Run(r => r.Fail(id, body.Reason ?? "No reason given.", body.AuthRequired == true)));
    }

    /// <summary>Runs a reporter call, then notifies the board and wakes the loop.</summary>
    public sealed class Reporter(IDbContextFactory<DevCraftDbContext> factory, EventHub events, TickCoordinator coordinator)
    {
        public async Task<IResult> Run(Func<AgentRunReporter, Core.Workflow.WorkflowResult> action)
        {
            await using var db = await factory.CreateDbContextAsync();
            var result = action(new AgentRunReporter(db, SystemClock.Instance));
            if (result.Ok)
            {
                events.Publish("run");
                coordinator.Trigger();
            }

            return ApiResults.From(result);
        }
    }
}
