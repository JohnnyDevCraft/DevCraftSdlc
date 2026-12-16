using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Domain.ManagerSync;
using DevCraft.Core.Logging;
using DevCraft.Core.ManagerSync;
using DevCraft.Core.ManagerSync.Connection;

namespace DevCraft.Service.Endpoints;

/// <summary>
/// DevCraft Manager settings, status, Connect, Disconnect, Sync Now and Reconcile (WI-128 R1 to R15, R25), and the retry,
/// resend and resend candidates of WI-151. Settings and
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

        MapHeldActions(manager);
        MapDiagnostics(manager);
    }

    /// <summary>
    /// The diagnostics reads (WI-151 TASK-104): the paged, filtered held list and completeness counts, from stored values
    /// only. Neither calls Manager, so neither needs the operator's approval.
    /// </summary>
    private static void MapDiagnostics(RouteGroupBuilder manager)
    {
        manager.MapGet("/held", async (string? type, Guid? projectId, string? reason, string? kind, string? text, string? cursor, int? pageSize, ManagerHeldRecordQuery query, CancellationToken cancellationToken) =>
        {
            ManagerSyncEntityType? entityType = null;
            if (!string.IsNullOrWhiteSpace(type))
            {
                if (!Enum.TryParse<ManagerSyncEntityType>(type, ignoreCase: true, out var parsed) || !Enum.IsDefined(parsed))
                {
                    return ApiResults.Bad($"type must be one of {string.Join(", ", Enum.GetNames<ManagerSyncEntityType>())}.");
                }

                entityType = parsed;
            }

            ManagerHoldKind? holdKind = null;
            if (!string.IsNullOrWhiteSpace(kind))
            {
                if (!Enum.TryParse<ManagerHoldKind>(kind, ignoreCase: true, out var parsed) || !Enum.IsDefined(parsed))
                {
                    return ApiResults.Bad($"kind must be one of {string.Join(", ", Enum.GetNames<ManagerHoldKind>())}.");
                }

                holdKind = parsed;
            }

            // Both are checked here, before the query, so a fault inside the query is a server error, not a "bad cursor"
            // (code review N2), and a page size out of range is refused instead of silently clamped (code review N4).
            if (!ManagerHeldRecordQuery.IsValidCursor(cursor))
            {
                return ApiResults.Bad(ManagerHeldRecordQuery.BadCursor);
            }

            if (pageSize is < 1 or > ManagerHeldFilter.MaxPageSize)
            {
                return ApiResults.Bad($"pageSize must be from 1 to {ManagerHeldFilter.MaxPageSize}.");
            }

            return Results.Ok(await query.ReadAsync(
                new ManagerHeldFilter(entityType, projectId, reason, holdKind, text, cursor, pageSize ?? ManagerHeldFilter.DefaultPageSize),
                cancellationToken));
        });

        manager.MapGet("/completeness", async (ManagerCompletenessReader reader, CancellationToken cancellationToken) =>
            Results.Ok(await reader.ReadAsync(cancellationToken)));
    }

    /// <summary>
    /// Retry of held records, resend of acknowledged records and the resend candidates from Manager's inventory (WI-151
    /// TASK-057, R10, R11). Retry and resend only change local sync rows and wake the loop; the next cycle sends.
    /// </summary>
    private static void MapHeldActions(RouteGroupBuilder manager)
    {
        manager.MapPost("/held/retry", async (ManagerHeldRetryRequest body, ManagerHoldRetry retry, ManagerSyncWakeup wakeup, EventHub events, IServiceActivityLog log, CancellationToken cancellationToken) =>
        {
            ManagerHoldRetryRequest request;
            switch (body.Scope)
            {
                case ManagerHoldRetryScope.Record when body.EntityType is { } type && body.SourceId is { } id:
                    request = ManagerHoldRetryRequest.ForRecord(type, id);
                    break;
                case ManagerHoldRetryScope.Project when body.ProjectId is { } projectId:
                    request = ManagerHoldRetryRequest.ForProject(projectId);
                    break;
                case ManagerHoldRetryScope.All:
                    request = ManagerHoldRetryRequest.All();
                    break;
                default:
                    return Results.BadRequest(new { error = "A record retry needs entityType and sourceId; a Project retry needs projectId." });
            }

            var changed = await retry.RetryAsync(request, cancellationToken);
            log.Log(Microsoft.Extensions.Logging.LogLevel.Information, "Manager", "held-retry", $"Retried {changed} held Manager sync record(s) ({body.Scope}).");
            Changed(changed, events, wakeup);
            return Results.Ok(new ManagerActionCountResponse(true, changed));
        });

        manager.MapPost("/resend", async (ManagerResendApiRequest body, ManagerResend resend, ManagerSyncWakeup wakeup, EventHub events, IServiceActivityLog log, CancellationToken cancellationToken) =>
        {
            if (body.Records is not { Count: > 0 } && body.ProjectId is null && body.EntityType is null)
            {
                return Results.BadRequest(new { error = "Choose records, a Project or an entity type to resend." });
            }

            var records = body.Records?.Select(r => new ManagerSyncRef(r.EntityType, r.SourceId)).ToList();
            var changed = await resend.ResendAsync(new ManagerResendRequest(records, body.ProjectId, body.EntityType), cancellationToken);
            log.Log(Microsoft.Extensions.Logging.LogLevel.Information, "Manager", "resend", $"Marked {changed} acknowledged Manager sync record(s) to send again.");
            Changed(changed, events, wakeup);
            return Results.Ok(new ManagerActionCountResponse(true, changed));
        });

        manager.MapGet("/resend-candidates", async (ManagerSyncSettingsStore settingsStore, ManagerSyncStateStore stateStore, ManagerInventoryReader inventory, IManagerAccessTokenProvider tokens, CancellationToken cancellationToken) =>
        {
            var settings = await settingsStore.GetAsync(cancellationToken);
            var state = await stateStore.GetAsync(cancellationToken);
            var origin = ManagerSyncSettingsStore.EffectiveOrigin(settings);
            if (!string.Equals(state.Origin, origin, StringComparison.Ordinal) || state.ConnectionStatus != ManagerSyncConnectionStatus.Connected)
            {
                return Results.Ok(Candidates(ManagerResendCandidates.Unavailable(ManagerSyncMessages.NotConnected)));
            }

            var capabilities = ManagerSyncCapabilities.Parse(state.Capabilities);
            if (!ManagerSyncCapabilities.Has(capabilities, ManagerSyncCapabilities.SyncInventory))
            {
                return Results.Ok(Candidates(ManagerResendCandidates.Unavailable(ManagerInventoryReader.NotOffered)));
            }

            try
            {
                var context = new DevCraft.Core.ManagerSync.Api.ManagerSyncCallContext(new Uri(origin), await tokens.GetAccessTokenAsync(cancellationToken), settings.InstallationKey!.Value);
                return Results.Ok(Candidates(await inventory.CandidatesAsync(context, capabilities, cancellationToken)));
            }
            catch (ManagerSyncTokenException)
            {
                return Results.Ok(Candidates(ManagerResendCandidates.Unavailable(ManagerInventoryReader.ReadFailed)));
            }
        });
    }

    private static void Changed(int changed, EventHub events, ManagerSyncWakeup wakeup)
    {
        if (changed > 0)
        {
            events.Publish(EventKind);
            wakeup.Wake();
        }
    }

    private static ManagerResendCandidatesView Candidates(ManagerResendCandidates candidates) =>
        new(candidates.Available, candidates.Reason, [.. candidates.Candidates.Select(c => new ManagerSyncRecordRefView(c.EntityType, c.SourceId))]);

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
