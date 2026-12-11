using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Data;
using DevCraft.Core.Launching;
using DevCraft.Core.Logging;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Service.Endpoints;

/// <summary>
/// VS Code and terminal discovery and Open in VS Code / Open in Terminal (WI-143 R1, R2). Launches run on the service's
/// machine, outside the tick gate, and write nothing but one activity-log line.
/// </summary>
public static class LaunchEndpoints
{
    public static void Map(WebApplication app)
    {
        // Discovery on every call: this is the rescan (R1.7). A saved install that is gone is listed as not found.
        app.MapGet("/api/editors", (ServiceEnvironment env, IEditorDiscoverer editors) =>
            Results.Ok(EditorChoice.List(editors.Discover(), env.Config.Editor.VsCode)));

        app.MapGet("/api/features/{id:guid}/launch-targets", async (Guid id, IDbContextFactory<DevCraftDbContext> factory, ServiceEnvironment env,
            IEditorDiscoverer editors, ITerminalDiscovery terminals) =>
        {
            await using var db = await factory.CreateDbContextAsync();
            var targets = Resolver(db, env, editors, terminals).Targets(id);
            return targets is null ? ApiResults.NotFound("Feature") : Results.Ok(targets);
        });

        app.MapPost("/api/launch", async (LaunchRequest body, IDbContextFactory<DevCraftDbContext> factory, ServiceEnvironment env,
            IEditorDiscoverer editors, ITerminalDiscovery terminals, IDetachedLauncher launcher, IServiceActivityLog log) =>
        {
            await using var db = await factory.CreateDbContextAsync();
            var plan = Resolver(db, env, editors, terminals).Resolve(body.Target?.Trim().ToLowerInvariant(), body.FeatureId, body.RepoId);
            if (plan.NotFound)
            {
                return Results.NotFound(new { error = plan.Message });
            }

            if (plan.Invalid)
            {
                return Results.BadRequest(new { error = plan.Message });
            }

            if (plan.Launch is null)
            {
                return Results.Conflict(new { error = plan.Message });
            }

            var result = launcher.Start(plan.Launch);
            if (!result.Launched)
            {
                return Results.Conflict(new { error = result.Message });
            }

            log.Log(LogLevel.Information, "Launch", body.Target ?? "", plan.Message);
            return Results.Ok(new LaunchResponse(true, plan.Message));
        });
    }

    private static LaunchResolver Resolver(DevCraftDbContext db, ServiceEnvironment env, IEditorDiscoverer editors, ITerminalDiscovery terminals) =>
        new(db, editors.Discover(), env.Config, terminals.Platform, terminals.Discover(), Directory.Exists);
}
