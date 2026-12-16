using DevCraft.Cli.Menus;
using DevCraft.Core.Api;
using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Domain.ManagerSync;

namespace DevCraft.Cli.Settings;

/// <summary>
/// Settings > DevCraft Manager (WI-128 TASK-142; R2, R5 to R7, R25a): the status the UI panel shows, settings edited in
/// a pre-filled Terminal.Gui form, Connect (opens the browser and waits with the sign-in wait Trello uses), Disconnect
/// (asks first), Sync now, Reconcile (only when Manager publishes <see cref="SafeFullSyncCapability"/>) and the remote
/// directives opt-in with the UI's warning.
/// </summary>
public sealed class ManagerScreen(CliSession session, IBrowserLauncher browser, SignInWait wait)
{
    /// <summary>Shown whenever sync goes to a Manager other than the default; the UI uses the same sentence.</summary>
    public const string CustomOriginWarning =
        "Your data syncs to a custom Manager server, not the default DevCraft Manager. Make sure you set this server yourself.";

    public const string ConnectChoice = "Connect";
    public const string DisconnectChoice = "Disconnect";
    public const string SyncNowChoice = "Sync now";
    public const string ReconcileChoice = "Reconcile";
    public const string EditSettingsChoice = "Edit settings";
    public const string DirectivesChoice = "Remote directives (opt-in)";
    public const string HeldChoice = "Held records";
    public const string CompletenessChoice = "Completeness";
    public const string ResendChoice = "Resend records";
    public const string Back = "Back";

    /// <summary>The capability Manager publishes once full and reconciliation sessions are safe (D4).</summary>
    public const string SafeFullSyncCapability = "safe-full-sync";

    /// <summary>The UI's message for a service without <c>/api/manager</c>, verbatim.</summary>
    public const string NotSupported = "This service does not support Manager.";

    /// <summary>The UI's opt-in warning, verbatim (A18, D11).</summary>
    public const string DirectivesWarning =
        "Remote directives let instructions sent from DevCraft Manager reach the agents on this machine, and a remote Run on a gated step opens a terminal on this machine. Turn this on only if you trust everyone who can send directives from your Manager. Manager's own directives setting must also be on.";

    /// <summary>The UI's reason for a disabled Reconcile, verbatim.</summary>
    public const string ReconcileUnavailable =
        "Reconcile is unavailable until this Manager publishes the safe-full-sync capability (WI-129).";

    public const string DisconnectWarning =
        "Disconnect from DevCraft Manager? The sign-in on this machine is removed and syncing stops. Local work data and settings stay.";

    public const string UrlChangeWarning =
        "Changing the Manager URL disconnects the current Manager and nothing is carried over. You will need to Connect again.";

    public const string OriginChangedNotice =
        "The Manager URL changed and the connection was reset. Connect again to sign in to the new Manager.";

    public const string SyncRequested = "Sync requested; it runs in the background.";
    public const string InvalidInterval = "The interval must be between 15 and 86400 seconds.";
    public const string InvalidUseDefault = "Use the default DevCraft Manager must be yes or no.";

    private const int MinInterval = 15;
    private const int MaxInterval = 86400;

    public static readonly IReadOnlyList<string> Choices =
        [ConnectChoice, DisconnectChoice, SyncNowChoice, ReconcileChoice, HeldChoice, CompletenessChoice, ResendChoice, EditSettingsChoice, DirectivesChoice, Back];

    public void Run()
    {
        while (true)
        {
            ApiResult<ManagerStatusView> loaded = session.Call(ct => session.Client.GetManagerStatusAsync(ct));
            if (loaded.Kind == ApiResultKind.NotFound)
            {
                session.Console.WriteStatus(NotSupported);
                return;
            }

            if (!loaded.IsSuccess || loaded.Value is null)
            {
                session.Report(loaded);
                return;
            }

            CliManagerAlert.Lines = CliManagerAlert.For(loaded.Value);
            foreach (string line in Lines(loaded.Value))
            {
                session.Console.WriteStatus(line);
            }

            switch (session.Console.Select($"DevCraft Manager - {Label(loaded.Value.Status)}", Choices))
            {
                case ConnectChoice:
                    Connect();
                    break;
                case DisconnectChoice:
                    Disconnect();
                    break;
                case SyncNowChoice:
                    SyncNow();
                    break;
                case ReconcileChoice:
                    Reconcile();
                    break;
                case EditSettingsChoice:
                    EditSettings();
                    break;
                case DirectivesChoice:
                    ToggleDirectives();
                    break;
                case HeldChoice:
                    new ManagerHeldScreen(session).Run();
                    break;
                case CompletenessChoice:
                    ShowCompleteness();
                    break;
                case ResendChoice:
                    new ManagerResendScreen(session).Run();
                    break;
                default:
                    return;
            }
        }
    }

    /// <summary>The R6 status lines, with held records and the redacted last error. Never shows a secret.</summary>
    public static IReadOnlyList<string> Lines(ManagerStatusView status)
    {
        List<string> lines =
        [
            $"Server: {status.EffectiveOrigin}{(status.UseDefaultOrigin ? " (default)" : "")}",
            $"Account: {status.Account ?? "not reported by Manager"}",
            $"Installation: {status.InstallationName} ({status.InstallationKey})",
            $"Last push: {When(status.LastPushAt, "never")} · Last pull: {When(status.LastPullAt, "never")} · Next attempt: {When(status.NextAttemptAt, "not scheduled")}",
            $"Pending directives: {status.PendingDirectiveCount}",
            $"Remote directives: {OnOff(status.DirectivesEnabled)} here, {OnOff(status.ServerDirectivesEnabled)} in Manager",
            status.Capabilities.Contains(SafeFullSyncCapability) ? "Reconcile: available" : $"Reconcile: {ReconcileUnavailable}",
        ];

        if (status.LastCycleOutcome != ManagerCycleOutcome.None)
        {
            // Partial is its own state: connected, but something was held, paused or not processed (WI-151 TASK-105).
            string reason = string.IsNullOrWhiteSpace(status.LastCycleReason) ? "" : $" - {status.LastCycleReason}";
            lines.Add($"Last sync: {status.LastCycleOutcome}{reason}{(status.LastCycleAt is { } cycleAt ? $" ({cycleAt.ToLocalTime():g})" : "")}");
        }

        if (status.ExcludedRecordCount > 0)
        {
            lines.Add($"Kept on this computer (local-only): {status.ExcludedRecordCount}");
        }

        if (status.IsCustomOrigin)
        {
            lines.Add($"Warning: {CustomOriginWarning}");
        }

        if (status.HeldRecordCount > 0)
        {
            lines.Add($"Held records: {status.HeldRecordCount}");
            lines.AddRange(status.HeldRecords.Select(h => string.IsNullOrWhiteSpace(h.DisplayName)
                ? $"  {h.EntityType} {h.SourceId}: {h.Reason}"
                : $"  {h.EntityType} {h.DisplayName} ({h.SourceId}): {h.Reason}"));
            if (status.HeldRecordCount > status.HeldRecords.Count)
            {
                lines.Add($"  ... and {status.HeldRecordCount - status.HeldRecords.Count} more");
            }
        }

        if (!string.IsNullOrWhiteSpace(status.CapabilityWarning))
        {
            lines.Add($"Warning: {status.CapabilityWarning}");
        }

        if (!string.IsNullOrWhiteSpace(status.LastError))
        {
            lines.Add($"Last error: {status.LastError}{(status.LastErrorAt is { } at ? $" ({at.ToLocalTime():g})" : "")}");
        }

        return lines;
    }

    /// <summary>Completeness per entity type and per Project (WI-151 TASK-105, R21).</summary>
    public void ShowCompleteness()
    {
        ApiResult<ManagerCompletenessView> loaded = session.Call(ct => session.Client.GetManagerCompletenessAsync(ct));
        if (!loaded.IsSuccess || loaded.Value is null)
        {
            session.Report(loaded);
            return;
        }

        session.Console.WriteStatus("By type:");
        foreach (ManagerCompletenessRowView row in loaded.Value.Types)
        {
            session.Console.WriteStatus(CompletenessLine(row));
        }

        session.Console.WriteStatus("By Project:");
        foreach (ManagerCompletenessRowView row in loaded.Value.Projects)
        {
            session.Console.WriteStatus(CompletenessLine(row));
        }
    }

    public static string CompletenessLine(ManagerCompletenessRowView row) =>
        $"  {row.Name ?? row.EntityType?.ToString() ?? row.ProjectId?.ToString()}: {row.Acknowledged} on Manager, {row.Pending} pending, {row.Held} held, {row.Excluded} kept on this computer";

    /// <summary>Starts the sign-in, opens the browser and waits until the service reports Connected or a failure.</summary>
    public SignInOutcome Connect()
    {
        ApiResult<ManagerConnectResponse> started = session.Call(ct => session.Client.ConnectManagerAsync(ct));
        if (!started.IsSuccess || started.Value is null)
        {
            session.Report(started);
            return SignInOutcome.NotStarted;
        }

        string url = started.Value.AuthorizeUrl;
        session.Console.WriteStatus($"Open this page to sign in to DevCraft Manager: {url}");
        if (!browser.Open(url))
        {
            session.Console.WriteStatus("No browser could be opened; open the link above by hand.");
        }

        session.Console.WriteStatus("Waiting for the DevCraft Manager sign-in (up to 10 minutes). Press Esc to cancel.");
        string? failure = null;
        SignInPoll Poll()
        {
            ApiResult<ManagerStatusView> polled = session.Call(ct => session.Client.GetManagerStatusAsync(ct));
            switch (polled.Value?.Status)
            {
                case null or ManagerSyncConnectionStatus.Connecting:
                    return SignInPoll.Pending;
                // Connect clears the last error and a finished sign-in leaves it empty. Connected with an error means the
                // service's sign-in window ended and it restored the previous connection (review N10).
                case ManagerSyncConnectionStatus.Connected when string.IsNullOrWhiteSpace(polled.Value.LastError):
                    return SignInPoll.Connected;
                default:
                    failure = polled.Value.LastError ?? $"The sign-in ended with the status {Label(polled.Value.Status)}.";
                    return SignInPoll.Failed;
            }
        }

        SignInOutcome outcome = wait.PollUntil(Poll);
        if (outcome == SignInOutcome.TimedOut)
        {
            // The CLI's window and the service's race: read the status once more and report what actually happened.
            outcome = Poll() switch
            {
                SignInPoll.Connected => SignInOutcome.Connected,
                SignInPoll.Failed => SignInOutcome.Failed,
                _ => SignInOutcome.TimedOut,
            };
        }

        session.Console.WriteStatus(outcome switch
        {
            SignInOutcome.Connected => "Connected to DevCraft Manager.",
            SignInOutcome.Failed => $"DevCraft Manager sign-in failed: {failure}",
            SignInOutcome.Cancelled => "DevCraft Manager sign-in cancelled. Connect again to retry.",
            _ => "DevCraft Manager sign-in timed out. Connect again to retry.",
        });
        return outcome;
    }

    public void Disconnect()
    {
        if (!session.Confirm(DisconnectWarning))
        {
            return;
        }

        ApiResult<ManagerDisconnectResponse> result = session.Call(ct => session.Client.DisconnectManagerAsync(ct));
        if (!result.IsSuccess)
        {
            session.Report(result);
            return;
        }

        // The body's warning (Manager was not told) is a note, not a failure: the local sign-in is gone either way (R14).
        session.Console.WriteStatus("Disconnected from DevCraft Manager.");
        if (!string.IsNullOrWhiteSpace(result.Value?.Warning))
        {
            session.Console.WriteStatus(result.Value.Warning);
        }
    }

    public void SyncNow()
    {
        ApiResult result = session.Call(ct => session.Client.SyncManagerNowAsync(ct));
        session.Report(result, SyncRequested);
    }

    /// <summary>Sends nothing until Manager publishes <see cref="SafeFullSyncCapability"/>, as the UI disables the button.</summary>
    public void Reconcile()
    {
        ApiResult<ManagerStatusView> status = session.Call(ct => session.Client.GetManagerStatusAsync(ct));
        if (!status.IsSuccess || status.Value is null)
        {
            session.Report(status);
            return;
        }

        if (!status.Value.Capabilities.Contains(SafeFullSyncCapability))
        {
            session.Console.WriteStatus(ReconcileUnavailable);
            return;
        }

        ApiResult result = session.Call(ct => session.Client.ReconcileManagerAsync(ct));
        session.Report(result, "Reconcile requested.");
    }

    /// <summary>
    /// One pre-filled form for server, client ID, interval and installation name. Only changed fields are sent, a URL
    /// change asks first, and a service refusal reopens the form with what was entered.
    /// </summary>
    public void EditSettings()
    {
        if (LoadSettings() is not { } current)
        {
            return;
        }

        var values = new Dictionary<string, string>
        {
            ["useDefault"] = current.UseDefaultOrigin ? "yes" : "no",
            ["customOrigin"] = current.CustomOrigin ?? "",
            ["clientIdOverride"] = current.ClientIdOverride ?? "",
            ["intervalSeconds"] = current.IntervalSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["installationName"] = current.InstallationName,
        };
        bool urlChangeConfirmed = false;
        while (true)
        {
            FieldEditResult form = session.Console.EditFields(new FieldEditOptions(
                $"DevCraft Manager settings (default server {current.DefaultOrigin})",
                [
                    new FieldEditField("useDefault", "Use the default DevCraft Manager (yes or no)", values["useDefault"]),
                    new FieldEditField("customOrigin", "Manager URL when not using the default (https://...)", values["customOrigin"]),
                    new FieldEditField("clientIdOverride", "Client ID override (blank uses the one Manager publishes)", values["clientIdOverride"]),
                    new FieldEditField("intervalSeconds", "Sync interval (seconds, 15 to 86400)", values["intervalSeconds"]),
                    new FieldEditField("installationName", "Installation name", values["installationName"], Required: true),
                ]));
            if (!form.Saved)
            {
                return;
            }

            foreach (string key in values.Keys.ToList())
            {
                values[key] = form.Values.TryGetValue(key, out string? entered) ? entered.Trim() : values[key];
            }

            bool? useDefault = YesNo(values["useDefault"]);
            List<string> errors = [];
            if (useDefault is null)
            {
                errors.Add(InvalidUseDefault);
            }

            if (!int.TryParse(values["intervalSeconds"], out int interval) || interval is < MinInterval or > MaxInterval)
            {
                errors.Add(InvalidInterval);
            }

            if (errors.Count > 0)
            {
                session.Console.WriteStatus(string.Join(Environment.NewLine, errors));
                continue;
            }

            var request = new ManagerSettingsRequest(
                UseDefaultOrigin: useDefault == current.UseDefaultOrigin ? null : useDefault,
                CustomOrigin: Changed(values["customOrigin"], current.CustomOrigin),
                ClientIdOverride: Changed(values["clientIdOverride"], current.ClientIdOverride),
                IntervalSeconds: interval == current.IntervalSeconds ? null : interval,
                InstallationName: Changed(values["installationName"], current.InstallationName));
            if (request == new ManagerSettingsRequest())
            {
                session.Console.WriteStatus("No changes.");
                return;
            }

            string newOrigin = useDefault!.Value ? current.DefaultOrigin : values["customOrigin"];
            if (!urlChangeConfirmed && !SameOrigin(newOrigin, current.EffectiveOrigin))
            {
                if (!session.Confirm(UrlChangeWarning))
                {
                    session.Console.WriteStatus("Manager settings not saved.");
                    return;
                }

                urlChangeConfirmed = true;
            }

            ApiResult<ManagerSettingsSaveResponse> saved = session.Call(ct => session.Client.SaveManagerSettingsAsync(request, ct));
            if (saved.Kind == ApiResultKind.BadInput)
            {
                session.Report(saved);
                continue;
            }

            session.Report(saved, "Manager settings saved.");
            if (saved.Value is { OriginChanged: true })
            {
                session.Console.WriteStatus(OriginChangedNotice);
            }

            return;
        }
    }

    /// <summary>Turning remote directives on asks with the UI's warning (shown once); turning them off asks too.</summary>
    public void ToggleDirectives()
    {
        if (LoadSettings() is not { } current)
        {
            return;
        }

        bool turnOn = !current.DirectivesEnabled;
        string question = turnOn
            ? $"{DirectivesWarning}{Environment.NewLine}Turn on remote directives?"
            : "Turn off remote directives? Instructions from DevCraft Manager stop running on this machine.";
        if (!session.Confirm(question))
        {
            session.Console.WriteStatus(turnOn ? "Remote directives stay off." : "Remote directives stay on.");
            return;
        }

        ApiResult<ManagerSettingsSaveResponse> saved = session.Call(ct =>
            session.Client.SaveManagerSettingsAsync(new ManagerSettingsRequest(DirectivesEnabled: turnOn), ct));
        session.Report(saved, turnOn ? "Remote directives are on." : "Remote directives are off.");
    }

    private ManagerSettingsView? LoadSettings()
    {
        ApiResult<ManagerSettingsView> loaded = session.Call(ct => session.Client.GetManagerSettingsAsync(ct));
        if (loaded.Kind == ApiResultKind.NotFound)
        {
            session.Console.WriteStatus(NotSupported);
            return null;
        }

        if (!loaded.IsSuccess || loaded.Value is null)
        {
            session.Report(loaded);
            return null;
        }

        return loaded.Value;
    }

    /// <summary>The entered text when it differs from the saved value (empty clears it), else null to keep the value.</summary>
    private static string? Changed(string entered, string? saved) =>
        string.Equals(entered, saved ?? "", StringComparison.Ordinal) ? null : entered;

    private static bool SameOrigin(string a, string b) =>
        string.Equals(a.TrimEnd('/'), b.TrimEnd('/'), StringComparison.OrdinalIgnoreCase);

    private static bool? YesNo(string text) => text.ToLowerInvariant() switch
    {
        "yes" or "y" or "true" => true,
        "no" or "n" or "false" => false,
        _ => null,
    };

    private static string OnOff(bool on) => on ? "on" : "off";

    private static string When(DateTime? at, string none) => at is { } value ? value.ToLocalTime().ToString("g") : none;

    /// <summary>The status as words, the same as the UI panel's labels: <c>Disabled</c> reads "Disabled by Manager".</summary>
    public static string Label(ManagerSyncConnectionStatus status) => status switch
    {
        ManagerSyncConnectionStatus.NotConnected => "Not connected",
        ManagerSyncConnectionStatus.ReconnectRequired => "Reconnect required",
        ManagerSyncConnectionStatus.Disconnected => "Disconnected by Manager",
        ManagerSyncConnectionStatus.Disabled => "Disabled by Manager",
        _ => status.ToString(),
    };
}
