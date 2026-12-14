using DevCraft.Core.Data;
using DevCraft.Core.Domain.ManagerSync;
using DevCraft.Core.Logging;
using DevCraft.Core.ManagerSync.Api;
using DevCraft.Core.ManagerSync.Connection;
using DevCraft.Core.ManagerSync.Directives;
using Microsoft.Extensions.Logging;

namespace DevCraft.Core.ManagerSync;

/// <summary>
/// One sync cycle in the Research T5 order (TASK-103): check the epoch; get an access token (refreshed when near expiry);
/// heartbeat with versions, schema, interval and counts, recording the server clock offset from <c>server_time</c> (A9);
/// read <c>installations/current</c> for status and <c>remote_directives_enabled</c>; refresh capabilities when due
/// (TASK-106); run directives (only when this cycle's heartbeat succeeded); scan and push; flush undelivered directive
/// events (the processor keeps to the current origin, A8); record last push and pull and the redacted error. A 401 is
/// refreshed once and retried. A disconnected, disabled or unauthorized installation, or a refused sign-in, stops the
/// cycle with the reason (R13); a 5xx or timeout is a failure the loop backs off from and never a revoked grant. State
/// written by a Disconnect or origin change during the cycle is never overwritten.
/// </summary>
public sealed class ManagerSyncCycle(
    ManagerSyncSettingsStore settingsStore,
    ManagerSyncStateStore stateStore,
    IManagerSyncApi api,
    IManagerAccessTokenProvider tokens,
    ManagerEpochGuard epochGuard,
    ManagerChangeScanner scanner,
    ManagerSyncPusher pusher,
    IManagerDirectiveProcessor directives,
    ManagerCapabilityRefresher capabilityRefresher,
    ManagerSyncActivityCounter activityCounter,
    ManagerSyncClientInfo clientInfo,
    ManagerErrorRedactor redactor,
    IManagerSyncNotifier notifier,
    IServiceActivityLog log,
    IClock clock,
    ManagerSyncRecordStore? records = null) : IManagerSyncCycle
{
    private const string Category = "Manager";

    public async Task<ManagerSyncCycleResult> RunAsync(bool reconcile, CancellationToken cancellationToken)
    {
        var settings = await settingsStore.GetAsync(cancellationToken);
        var origin = ManagerSyncSettingsStore.EffectiveOrigin(settings);
        var state = await stateStore.GetAsync(cancellationToken);
        if (!Records(state, origin))
        {
            return ManagerSyncCycleResult.Stopped(
                state.ConnectionStatus == ManagerSyncConnectionStatus.ReconnectRequired && state.LastError is not null
                    ? state.LastError
                    : ManagerSyncMessages.NotConnected);
        }

        try
        {
            return await CycleAsync(settings, state, origin, reconcile, cancellationToken);
        }
        catch (ManagerSyncTokenException exception) when (exception.Kind == ManagerSyncErrorKind.ReconnectRequired)
        {
            return await StopAsync(origin, ManagerSyncConnectionStatus.ReconnectRequired, exception.Message, cancellationToken);
        }
        catch (ManagerSyncTokenException exception)
        {
            return await FailAsync(origin, exception.Message, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return await FailAsync(origin, $"Sync with DevCraft Manager failed unexpectedly ({exception.GetType().Name}).", cancellationToken);
        }
    }

    private async Task<ManagerSyncCycleResult> CycleAsync(
        ManagerSyncSettings settings, ManagerSyncState state, string origin, bool reconcile, CancellationToken cancellationToken)
    {
        var key = settings.InstallationKey!.Value;
        var epoch = await epochGuard.EnsureAsync(cancellationToken);
        if (epoch.NewEpoch)
        {
            log.Log(LogLevel.Information, Category, "new-epoch", $"Started a new Manager sync epoch. {epoch.Reason}");
        }

        var context = await ContextAsync(origin, key, cancellationToken);

        // Heartbeat (R16): its success gates the directive step and the 5xx isolation count (A9, A11).
        var activity = await activityCounter.CountAsync(cancellationToken);
        var body = new ManagerSyncHeartbeat(
            settings.IntervalSeconds,
            activity.ActiveWork,
            activity.ActiveAgents,
            clientInfo.DevCraftVersion,
            clientInfo.ServiceVersion,
            DatabaseInitializer.CurrentSchemaVersion,
            ManagerOAuthDefaults.ProtocolVersion);
        (var heartbeat, context) = await CallAsync(context, c => api.HeartbeatAsync(c, body, cancellationToken), cancellationToken);
        if (Stops(heartbeat.Error, heartbeat.Value?.Status) is { } heartbeatStop)
        {
            return await StopAsync(origin, heartbeatStop.Status, heartbeatStop.Reason, cancellationToken);
        }

        var healthy = heartbeat.Succeeded;
        TimeSpan? offset = healthy ? heartbeat.Value!.ServerTime.UtcDateTime - clock.UtcNow : null;

        bool? serverDirectives = null;
        var capabilities = ManagerSyncCapabilities.Parse(state.Capabilities);
        if (healthy)
        {
            (var current, context) = await CallAsync(context, c => api.GetCurrentInstallationAsync(c, cancellationToken), cancellationToken);
            var installation = current.Value;
            var status = installation is { IsEnabled: false } ? ManagerSyncInstallationStatus.Disabled : installation?.Status;
            if (Stops(current.Error, status) is { } currentStop)
            {
                return await StopAsync(origin, currentStop.Status, currentStop.Reason, cancellationToken);
            }

            serverDirectives = installation is null ? null : installation.RemoteDirectivesEnabled == true;
            capabilities = await capabilityRefresher.RefreshIfDueAsync(origin, settings.ClientIdOverride, cancellationToken);
        }

        var storedOffset = state.ClockOffsetMilliseconds is { } milliseconds ? TimeSpan.FromMilliseconds(milliseconds) : TimeSpan.Zero;
        var directiveContext = new ManagerDirectiveCycleContext(c => ContextAsync(origin, key, c), origin, offset ?? storedOffset, serverDirectives ?? false);
        var pulled = healthy && await DirectiveStepAsync(() => directives.ProcessAsync(directiveContext, cancellationToken), "directives-failed");

        await scanner.ScanAsync(cancellationToken);
        context = await ContextAsync(origin, key, cancellationToken);
        var push = await pusher.PushAsync(new ManagerPushRequest(context, origin, epoch.Epoch, capabilities, healthy, reconcile), cancellationToken);
        if (push.Error?.Kind == ManagerSyncErrorKind.Unauthenticated)
        {
            // The next cycle uses the new token; a refused refresh stops the cycle here (R13).
            await tokens.RefreshAfterUnauthorizedAsync(cancellationToken);
        }

        if (Stops(push.Error, null) is { } pushStop)
        {
            return await StopAsync(origin, pushStop.Status, pushStop.Reason, cancellationToken);
        }

        await DirectiveStepAsync(() => directives.FlushEventsAsync(directiveContext, cancellationToken), "directive-events-failed");

        return await RecordAsync(origin, new CycleFacts(heartbeat.Value, offset, serverDirectives, pulled, push, heartbeat.Error ?? push.Error), cancellationToken);
    }

    private async Task<ManagerSyncCycleResult> RecordAsync(string origin, CycleFacts facts, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var push = facts.Push;
        var error = facts.Error is null ? null : redactor.Redact(facts.Error.Message) ?? "";
        var (outcome, outcomeReason) = error is not null
            ? (ManagerCycleOutcome.Failed, error)
            : await PartialOrCompleteAsync(push, cancellationToken);
        var changed = false;
        await stateStore.UpdateAsync(s =>
        {
            if (!Records(s, origin))
            {
                return;
            }

            var before = Visible(s);
            s.LastCycleOutcome = outcome;
            s.LastCycleAt = now;
            s.LastCycleReason = outcomeReason;
            if (facts.Offset is { } offset)
            {
                s.ClockOffsetMilliseconds = (long)Math.Round(offset.TotalMilliseconds);
            }

            if (facts.Heartbeat is { } heartbeat)
            {
                s.PendingDirectiveCount = heartbeat.PendingDirectives;
            }

            if (facts.ServerDirectives is { } enabled)
            {
                s.ServerDirectivesEnabled = enabled;
            }

            if (facts.Pulled)
            {
                s.LastPullAt = now;
            }

            if (push.Error is null)
            {
                s.LastPushAt = now;
            }

            if (error is null)
            {
                // A standing condition such as a paused type is shown, but it is not a failure.
                s.ConnectionStatus = ManagerSyncConnectionStatus.Connected;
                if (!string.Equals(s.LastError, push.Reason, StringComparison.Ordinal))
                {
                    s.LastError = push.Reason;
                    s.LastErrorAt = push.Reason is null ? null : now;
                }
            }
            else
            {
                s.ConnectionStatus = ManagerSyncConnectionStatus.Error;
                s.LastError = error;
                s.LastErrorAt = now;
            }

            changed = before != Visible(s);
        }, cancellationToken);

        if (changed || push.Processed > 0 || push.Held > 0)
        {
            notifier.Changed();
        }

        if (push.Processed > 0 || push.Held > 0)
        {
            log.Log(LogLevel.Information, Category, "pushed",
                $"Sent {push.Processed} records to DevCraft Manager" + (push.Held > 0 ? $"; {push.Held} held." : "."));
        }

        if (error is not null)
        {
            log.Log(LogLevel.Warning, Category, "sync-failed", error);
            return ManagerSyncCycleResult.Failed(error);
        }

        return ManagerSyncCycleResult.Succeeded();
    }

    /// <summary>
    /// Partial when a session was Partial, a standing condition such as a paused type remains, or records are still held
    /// (not excluded); otherwise Complete (WI-151 TASK-100, R19). The connection status is not affected.
    /// </summary>
    private async Task<(ManagerCycleOutcome Outcome, string? Reason)> PartialOrCompleteAsync(ManagerPushOutcome push, CancellationToken cancellationToken)
    {
        if (push.Reason is { } standing)
        {
            return (ManagerCycleOutcome.Partial, standing);
        }

        var held = records is null ? push.Held : await records.CountHeldAsync(cancellationToken);
        if (held > 0)
        {
            return (ManagerCycleOutcome.Partial, held == 1 ? HeldOne : string.Format(System.Globalization.CultureInfo.InvariantCulture, HeldMany, held));
        }

        return push.Sessions.Any(s => s.CompletedAs == ManagerSyncSessionStatus.Partial)
            ? (ManagerCycleOutcome.Partial, NotAllProcessed)
            : (ManagerCycleOutcome.Complete, null);
    }

    public const string HeldOne = "1 record is held and was not sent; see the held list.";

    public const string HeldMany = "{0} records are held and were not sent; see the held list.";

    public const string NotAllProcessed = "Manager did not process every record in the last session.";

    private async Task<ManagerSyncCycleResult> FailAsync(string origin, string message, CancellationToken cancellationToken)
    {
        var reason = redactor.Redact(message) ?? "";
        await ChangeAsync(origin, ManagerSyncConnectionStatus.Error, reason, stopping: false, cancellationToken);
        log.Log(LogLevel.Warning, Category, "sync-failed", reason);
        return ManagerSyncCycleResult.Failed(reason);
    }

    private async Task<ManagerSyncCycleResult> StopAsync(string origin, ManagerSyncConnectionStatus status, string message, CancellationToken cancellationToken)
    {
        var reason = redactor.Redact(message) ?? "";
        await ChangeAsync(origin, status, reason, stopping: true, cancellationToken);
        log.Log(LogLevel.Warning, Category, "sync-stopped", $"Sync with DevCraft Manager stopped until the operator acts: {reason}");
        return ManagerSyncCycleResult.Stopped(reason);
    }

    private async Task ChangeAsync(string origin, ManagerSyncConnectionStatus status, string reason, bool stopping, CancellationToken cancellationToken)
    {
        var changed = false;
        await stateStore.UpdateAsync(s =>
        {
            var writable = Records(s, origin)
                           || (stopping && s.ConnectionStatus == ManagerSyncConnectionStatus.ReconnectRequired && string.Equals(s.Origin, origin, StringComparison.Ordinal));
            if (!writable)
            {
                return;
            }

            var before = Visible(s);
            s.ConnectionStatus = status;
            s.LastError = reason;
            s.LastErrorAt = clock.UtcNow;
            s.LastCycleOutcome = ManagerCycleOutcome.Failed;
            s.LastCycleAt = clock.UtcNow;
            s.LastCycleReason = reason;
            if (stopping)
            {
                s.NextAttemptAt = null;
            }

            changed = before != Visible(s);
        }, cancellationToken);

        if (changed)
        {
            notifier.Changed();
        }
    }

    /// <summary>Runs a directive step; a failure in it is logged and never stops the push (R26 to R33a run in Phase 10).</summary>
    private async Task<bool> DirectiveStepAsync(Func<Task> step, string action)
    {
        try
        {
            await step();
            return true;
        }
        catch (Exception exception) when (exception is not (OperationCanceledException or ManagerSyncTokenException))
        {
            log.Log(LogLevel.Error, Category, action, $"The Manager directive step failed ({exception.GetType().Name}).");
            return false;
        }
    }

    private async Task<ManagerSyncCallContext> ContextAsync(string origin, Guid key, CancellationToken cancellationToken) =>
        new(new Uri(origin), await tokens.GetAccessTokenAsync(cancellationToken), key);

    /// <summary>Makes one call; after a 401 refreshes the token once (shared with other callers) and retries.</summary>
    private async Task<(ManagerSyncResult<T> Result, ManagerSyncCallContext Context)> CallAsync<T>(
        ManagerSyncCallContext context, Func<ManagerSyncCallContext, Task<ManagerSyncResult<T>>> call, CancellationToken cancellationToken)
    {
        var result = await call(context);
        if (result.Error?.Kind != ManagerSyncErrorKind.Unauthenticated)
        {
            return (result, context);
        }

        context = context with { AccessToken = await tokens.RefreshAfterUnauthorizedAsync(cancellationToken) };
        return (await call(context), context);
    }

    /// <summary>The stop a Manager answer calls for (R13), or null when the cycle carries on.</summary>
    private static (ManagerSyncConnectionStatus Status, string Reason)? Stops(ManagerSyncError? error, ManagerSyncInstallationStatus? status)
    {
        if (status == ManagerSyncInstallationStatus.Disconnected)
        {
            return (ManagerSyncConnectionStatus.Disconnected, ManagerSyncErrorMessages.Disconnected);
        }

        if (status == ManagerSyncInstallationStatus.Disabled)
        {
            return (ManagerSyncConnectionStatus.Disabled, ManagerSyncErrorMessages.Disabled);
        }

        return error?.Kind switch
        {
            ManagerSyncErrorKind.Disconnected => (ManagerSyncConnectionStatus.Disconnected, error.Message),
            ManagerSyncErrorKind.Disabled => (ManagerSyncConnectionStatus.Disabled, error.Message),
            ManagerSyncErrorKind.NotAuthorizedForInstallation or ManagerSyncErrorKind.UnknownInstallation or ManagerSyncErrorKind.OwnedByOtherAccount
                or ManagerSyncErrorKind.ScopeMissing or ManagerSyncErrorKind.InstallationKeyMissing =>
                (ManagerSyncConnectionStatus.ReconnectRequired, $"{error.Message} Connect to DevCraft Manager again."),
            _ => null,
        };
    }

    /// <summary>Whether a cycle may run and record for this state: the same origin and a status that cycles or waits for Sync Now.</summary>
    private static bool Records(ManagerSyncState state, string origin) =>
        string.Equals(state.Origin, origin, StringComparison.Ordinal)
        && state.ConnectionStatus is ManagerSyncConnectionStatus.Connected or ManagerSyncConnectionStatus.Error
            or ManagerSyncConnectionStatus.Disconnected or ManagerSyncConnectionStatus.Disabled;

    private static (ManagerSyncConnectionStatus, string?, int, bool, ManagerCycleOutcome, string?) Visible(ManagerSyncState state) =>
        (state.ConnectionStatus, state.LastError, state.PendingDirectiveCount, state.ServerDirectivesEnabled, state.LastCycleOutcome, state.LastCycleReason);

    private sealed record CycleFacts(
        ManagerSyncHeartbeatResult? Heartbeat,
        TimeSpan? Offset,
        bool? ServerDirectives,
        bool Pulled,
        ManagerPushOutcome Push,
        ManagerSyncError? Error);
}
