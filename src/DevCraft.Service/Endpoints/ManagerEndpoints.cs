using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Domain.ManagerSync;
using DevCraft.Core.Logging;
using DevCraft.Core.ManagerSync;
using DevCraft.Core.ManagerSync.Connection;

namespace DevCraft.Service.Endpoints;

/// <summary>
/// DevCraft Manager settings, status, Connect, Disconnect, Sync Now and Reconcile (WI-128 R1 to R15, R25). Settings and
/// status read and write the local database only and never call Manager; Connect and Disconnect do; Sync Now and Reconcile
/// only wake the background sync loop (a saved setting and a finished Connect wake it too). Every change publishes a <see cref="EventKind"/>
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

        manager.MapPut("/settings", async (ManagerSettingsRequest body, ManagerSyncSettingsStore store, ManagerConnectionService connection, ManagerSyncWakeup wakeup, EventHub events, IManagerSyncNotifier notifier, IServiceActivityLog log, CancellationToken cancellationToken) =>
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

            if (result.DirectivesTurnedOn)
            {
                // Security review 2, finding 1: every agent run holds the API token, so this opt-in can be flipped
                // without the operator at the screen. It is never silent: a warning and a banner in the UI and CLI.
                log.Log(Microsoft.Extensions.Logging.LogLevel.Warning, "Manager", "directives-enabled",
                    "Remote directives were turned on. DevCraft Manager can now move, run, return and comment on Features on this machine when its own directives setting is on.");
                notifier.DirectivesEnabled();
            }

            events.Publish(EventKind);
            // A new interval or origin applies now, not after the current wait (R5).
            wakeup.Wake();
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

        // Sync Now (TASK-105): wakes the background loop and returns at once; a running cycle finishes first, never two at a time.
        // Refused like Reconcile when no cycle would run, so the operator is not told a sync was requested (review S5).
        manager.MapPost("/sync", async (ManagerSyncSettingsStore settingsStore, ManagerSyncStateStore stateStore, ManagerSyncWakeup wakeup, CancellationToken cancellationToken) =>
        {
            var settings = await settingsStore.GetAsync(cancellationToken);
            var state = await stateStore.GetAsync(cancellationToken);
            if (!SyncCanRun(state, ManagerSyncSettingsStore.EffectiveOrigin(settings)))
            {
                return Results.Conflict(new { ok = false, error = ManagerSyncMessages.NotConnected });
            }

            wakeup.Wake();
            return Results.Accepted(value: new { ok = true });
        });

        // Reconcile (TASK-105, R25): the next cycle runs a Reconciliation session, only when Manager publishes safe-full-sync.
        manager.MapPost("/reconcile", async (ManagerSyncSettingsStore settingsStore, ManagerSyncStateStore stateStore, ManagerSyncWakeup wakeup, CancellationToken cancellationToken) =>
        {
            var settings = await settingsStore.GetAsync(cancellationToken);
            var state = await stateStore.GetAsync(cancellationToken);
            if (!SyncCanRun(state, ManagerSyncSettingsStore.EffectiveOrigin(settings)))
            {
                return Results.Conflict(new { ok = false, error = ManagerSyncMessages.NotConnected });
            }

            if (!ManagerSyncCapabilities.HasSafeFullSync(ManagerSyncCapabilities.Parse(state.Capabilities)))
            {
                return Results.Conflict(new { ok = false, error = ManagerSyncMessages.ReconcileNeedsNewerManager });
            }

            wakeup.RequestReconcile();
            return Results.Accepted(value: new { ok = true });
        });
    }

    /// <summary>Whether a cycle runs for this state: signed in to the effective origin (an operator request also retries a stopped installation).</summary>
    private static bool SyncCanRun(ManagerSyncState state, string origin) =>
        string.Equals(state.Origin, origin, StringComparison.Ordinal)
        && state.ConnectionStatus is ManagerSyncConnectionStatus.Connected or ManagerSyncConnectionStatus.Error
            or ManagerSyncConnectionStatus.Disconnected or ManagerSyncConnectionStatus.Disabled;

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
