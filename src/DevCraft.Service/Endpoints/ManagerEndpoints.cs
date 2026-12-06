using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Domain.ManagerSync;
using DevCraft.Core.Logging;
using DevCraft.Core.ManagerSync;

namespace DevCraft.Service.Endpoints;

/// <summary>
/// DevCraft Manager settings and status (WI-128 R1 to R9). These endpoints read and write the local database only; none
/// of them calls Manager. Every change publishes a <see cref="EventKind"/> event.
/// </summary>
public static class ManagerEndpoints
{
    /// <summary>The server-sent event kind published on every Manager settings or state change.</summary>
    public const string EventKind = "manager";

    public static void Map(WebApplication app)
    {
        var manager = app.MapGroup("/api/manager");

        manager.MapGet("/settings", async (ManagerSyncSettingsStore store, CancellationToken cancellationToken) =>
            Results.Ok(View(await store.GetAsync(cancellationToken))));

        manager.MapPut("/settings", async (ManagerSettingsRequest body, ManagerSyncSettingsStore store, EventHub events, IServiceActivityLog log, CancellationToken cancellationToken) =>
        {
            var result = await store.UpdateAsync(body, cancellationToken);
            if (result.Refusal is not null)
            {
                return Results.Conflict(new { ok = false, error = result.Refusal });
            }

            if (!result.Ok)
            {
                return Results.BadRequest(new { error = string.Join(" ", result.Errors.Values), errors = result.Errors });
            }

            if (result.OriginChanged)
            {
                log.Log(Microsoft.Extensions.Logging.LogLevel.Warning, "Manager", "origin-changed",
                    $"Manager origin changed to {ManagerSyncSettingsStore.EffectiveOrigin(result.Settings!)}; the connection was reset and needs a new Connect.");
            }

            events.Publish(EventKind);
            return Results.Ok(new ManagerSettingsSaveResponse(true, result.OriginChanged, View(result.Settings!)));
        });

        manager.MapGet("/status", async (ManagerSyncStatusReader status, CancellationToken cancellationToken) =>
            Results.Ok(await status.ReadAsync(cancellationToken)));
    }

    private static ManagerSettingsView View(ManagerSyncSettings settings) => new(
        settings.UseDefaultOrigin,
        ManagerSyncDefaults.DefaultOrigin,
        settings.CustomOrigin,
        ManagerSyncSettingsStore.EffectiveOrigin(settings),
        settings.ClientIdOverride,
        settings.IntervalSeconds,
        settings.DirectivesEnabled,
        settings.InstallationKey!.Value,
        settings.InstallationName!,
        settings.UpdatedAt);
}
