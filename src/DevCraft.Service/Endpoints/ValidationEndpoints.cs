using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Automation;
using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Service.Endpoints;

/// <summary>What a Build &amp; Test run calls (WI-145 R33, R34): submit a command, wait for it, report the end.</summary>
public static class ValidationEndpoints
{
    /// <summary>Well inside the 150 seconds an agent's client waits for an answer (A7).</summary>
    private const int LongestWaitSeconds = 60;

    public static void Map(WebApplication app)
    {
        var validation = app.MapGroup("/api/runs/{id:guid}/validation");

        validation.MapPost("/commands", (Guid id, ValidationCommandRequest body, ValidationCommandRunner runner) =>
        {
            if (!Enum.TryParse<ValidationCommandKind>(body.Kind, ignoreCase: true, out var kind) || !Enum.IsDefined(kind))
            {
                return ApiResults.Bad("kind must be \"build\" or \"test\".");
            }

            if (string.IsNullOrWhiteSpace(body.Command))
            {
                return ApiResults.Bad("A command is required.");
            }

            if (Core.Workflow.AutoMerge.ValidationCommandText.Refusal(body.Command) is { } hidden)
            {
                return ApiResults.Bad(hidden);
            }

            var started = runner.Start(id, kind, body.Command);
            return started.Id is { } command ? Results.Ok(new { id = command, status = "running" }) : ApiResults.From(Core.Workflow.WorkflowResult.Fail(started.Error!));
        });

        validation.MapGet("/commands/{commandId:guid}", async (Guid id, Guid commandId, int? wait, ValidationCommandRunner runner,
            IDbContextFactory<DevCraftDbContext> factory, IHostApplicationLifetime lifetime, CancellationToken cancellationToken) =>
        {
            // The wait ends when the service stops, and the answer is the command's state at that moment (WI-160 R14).
            using var waiting = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, lifetime.ApplicationStopping);
            await runner.WaitAsync(id, commandId, TimeSpan.FromSeconds(Math.Clamp(wait ?? 0, 0, LongestWaitSeconds)), waiting.Token);
            await using var db = await factory.CreateDbContextAsync(cancellationToken);
            var command = await db.ValidationCommands.AsNoTracking().FirstOrDefaultAsync(c => c.Id == commandId && c.RunId == id, cancellationToken);
            return command is null ? ApiResults.NotFound("Command") : Results.Ok(ValidationCommandView.Of(command, DateTime.UtcNow, withTail: true));
        });

        validation.MapPost("/complete", (Guid id, ValidationReportRequest body, RunEndpoints.Reporter reporter) =>
            reporter.Run(id, body.Announce, r => r.CompleteValidation(id, body.Outcome, body.Comment, body.TestsPassed, body.TestsFailed)));
    }
}
