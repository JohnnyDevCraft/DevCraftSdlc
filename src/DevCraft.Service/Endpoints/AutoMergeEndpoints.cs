using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using DevCraft.Core.Logging;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Service.Endpoints;

/// <summary>
/// The only writers of the two automatic merge switches (WI-145 R1 to R4). Both run under the engine lock, so a merge
/// decision never reads a switch halfway through a change, and both apply at once.
/// </summary>
public static class AutoMergeEndpoints
{
    /// <summary>The service log category of every switch change.</summary>
    public const string LogCategory = "AutoMerge";

    private const string Missing = "enabled must be true or false.";

    public static void Map(WebApplication app)
    {
        app.MapPut("/api/projects/{id:guid}/auto-merge", async (Guid id, AutoMergeSwitchRequest body, TickCoordinator coordinator, EventHub events, IServiceActivityLog log) =>
        {
            if (body.Enabled is not { } enabled)
            {
                return ApiResults.Bad(Missing);
            }

            var (found, name, changed) = await coordinator.WithEngineAsync((_, db) =>
            {
                var project = db.Projects.FirstOrDefault(p => p.Id == id);
                if (project is null)
                {
                    return (false, "", false);
                }

                var changes = project.AutoMerge != enabled;
                project.AutoMerge = enabled;
                db.SaveChanges();
                if (changes && enabled)
                {
                    MakeDue(db, id);
                }

                return (true, project.Name, changes);
            }, CancellationToken.None);
            if (!found)
            {
                return ApiResults.NotFound(nameof(Project));
            }

            if (changed)
            {
                Audit(log, $"Project {name}", enabled, new Dictionary<string, string> { ["projectId"] = id.ToString() });
                events.Publish("project", id);
                events.Publish("feature");
                coordinator.Trigger();
            }

            return Results.Ok(new { ok = true, enabled });
        });

        app.MapPut("/api/settings/auto-merge", async (AutoMergeSwitchRequest body, ServiceEnvironment environment, TickCoordinator coordinator, EventHub events, IServiceActivityLog log) =>
        {
            if (body.Enabled is not { } enabled)
            {
                return ApiResults.Bad(Missing);
            }

            var changed = await coordinator.WithEngineAsync((_, db) =>
            {
                var changes = environment.SetAutoMerge(enabled);
                if (changes && enabled)
                {
                    MakeDue(db, null);
                }

                return changes;
            }, CancellationToken.None);
            if (changed)
            {
                Audit(log, "the service", enabled, null);
                events.Publish("settings");
                events.Publish("feature");
                coordinator.Trigger();
            }

            return Results.Ok(new { ok = true, enabled });
        });
    }

    /// <summary>The Features the switch affects are read again in the next pass instead of at their planned time.</summary>
    private static void MakeDue(DevCraftDbContext db, Guid? projectId) => db.FeatureMergeStates
        .Where(s => s.Feature.Status == FeatureStatus.Approval && (projectId == null || s.Feature.ProjectId == projectId))
        .ExecuteUpdate(s => s.SetProperty(m => m.NextPollAt, (DateTime?)null));

    /// <summary>DevCraft cannot tell an agent's call from the operator's, so the entry says what changed, never who did it (C6).</summary>
    private static void Audit(IServiceActivityLog log, string what, bool enabled, IReadOnlyDictionary<string, string>? relatedIds) =>
        log.Log(LogLevel.Information, LogCategory, "switch",
            $"Automatic merge for {what} changed from {Word(!enabled)} to {Word(enabled)} through the API.", relatedIds: relatedIds);

    private static string Word(bool on) => on ? "on" : "off";
}
