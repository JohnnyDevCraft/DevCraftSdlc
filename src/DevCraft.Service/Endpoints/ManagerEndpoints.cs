using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Domain.ManagerSync;
using DevCraft.Core.Logging;
using DevCraft.Core.ManagerSync;
using DevCraft.Core.ManagerSync.Connection;

namespace DevCraft.Service.Endpoints;

/// <summary>
/// DevCraft Manager settings, status, Connect and Disconnect (WI-128 R1 to R15). Settings and status read and write the
/// local database only and never call Manager; Connect and Disconnect do. Every change publishes a <see cref="EventKind"/>
/// event. All of them sit under <c>/api/manager</c>, which agents must ask the operator about first (R9).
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

        manager.MapPut("/settings", async (ManagerSettingsRequest body, ManagerSyncSettingsStore store, ManagerConnectionService connection, EventHub events, IServiceActivityLog log, CancellationToken cancellationToken) =>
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
                await connection.ResetAsync();
                log.Log(Microsoft.Extensions.Logging.LogLevel.Warning, "Manager", "origin-changed",
                    $"Manager origin changed to {ManagerSyncSettingsStore.EffectiveOrigin(result.Settings!)}; the connection was reset and needs a new Connect.");
            }

            events.Publish(EventKind);
            return Results.Ok(new ManagerSettingsSaveResponse(true, result.OriginChanged, View(result.Settings!)));
        });

        manager.MapGet("/status", async (ManagerSyncStatusReader status, CancellationToken cancellationToken) =>
            Results.Ok(await status.ReadAsync(cancellationToken)));

        // Starts a sign-in (R4, R10, R11): the client opens the returned URL in the system browser; the loopback listener does the rest.
        manager.MapPost("/connect", async (ManagerConnectionService connection, CancellationToken cancellationToken) =>
        {
            var result = await connection.ConnectAsync(cancellationToken);
            return result.Ok ? Results.Ok(new ManagerConnectResponse(result.AuthorizeUrl!)) : ApiResults.Bad(result.Error!);
        });

        // Tells Manager when it can and always removes the local sign-in; local data and settings stay (R14).
        manager.MapDelete("/connection", async (ManagerConnectionService connection, CancellationToken cancellationToken) =>
        {
            var result = await connection.DisconnectAsync(cancellationToken);
            return result.Ok
                ? Results.Ok(new ManagerDisconnectResponse(true, result.ManagerNotified, result.Warning))
                : Results.Conflict(new { ok = false, error = result.Error });
        });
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
