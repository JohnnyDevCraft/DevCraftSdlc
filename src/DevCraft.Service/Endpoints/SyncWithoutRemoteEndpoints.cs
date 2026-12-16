using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Domain;
using DevCraft.Core.Logging;
using DevCraft.Core.ManagerSync;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace DevCraft.Service.Endpoints;

/// <summary>
/// The only writer of a Project's "Sync without a remote" switch (WI-151 TASK-075, D3, R15). Off, a Project with no remote
/// stays on this machine with everything under it; on, it is sent to a Manager that accepts local-only Projects. The generic
/// Project create and update never change it. Every real change leaves one service log line.
/// </summary>
public static class SyncWithoutRemoteEndpoints
{
    public const string LogCategory = "Projects";

    public static void Map(WebApplication app)
    {
        app.MapPut("/api/projects/{id:guid}/sync-without-remote", async (Guid id, SyncWithoutRemoteRequest body, IDbContextFactory<Core.Data.DevCraftDbContext> factory, EventHub events, IServiceActivityLog log, ManagerSyncWakeup wakeup) =>
        {
            if (body.Enabled is not { } enabled)
            {
                return ApiResults.Bad("enabled must be true or false.");
            }

            await using var db = await factory.CreateDbContextAsync();
            var project = await db.Projects.FirstOrDefaultAsync(p => p.Id == id);
            if (project is null)
            {
                return ApiResults.NotFound(nameof(Project));
            }

            if (project.SyncWithoutRemote != enabled)
            {
                project.SyncWithoutRemote = enabled;
                await db.SaveChangesAsync();
                log.Log(LogLevel.Information, LogCategory, "sync-without-remote",
                    $"Sync without a remote turned {(enabled ? "on" : "off")} for Project {project.Name}.",
                    relatedIds: new Dictionary<string, string> { ["projectId"] = id.ToString() });
                events.Publish("project", id);
                wakeup.Wake();
            }

            return Results.Ok(new { ok = true, enabled });
        });
    }
}
