using System.Net;
using System.Text.Json;
using DevCraft.Cli.Settings;
using DevCraft.Cli.Tests.Beta12;
using DevCraft.Core.Api;
using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Domain.ManagerSync;

namespace DevCraft.Cli.Tests.Beta13;

/// <summary>
/// WI-128 TEST-143 (TASK-142, R2, R5 to R7, R25a): Settings > DevCraft Manager shows the same fields and offers the same
/// actions as the UI panel. Edits go through pre-filled Terminal.Gui forms, Disconnect confirms, Connect opens the browser
/// and waits with the sign-in wait Trello uses.
/// </summary>
public sealed class ManagerScreenTests
{
    private const string DefaultOrigin = "https://manage.xelseor.com";
    private const string HeldReason = "Manager requires a remote repo URL (WI-129)";
    private static readonly Guid InstallationKey = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid HeldProject = Guid.Parse("44444444-4444-4444-4444-444444444444");

    private static ManagerSettingsView Settings(bool useDefault = true, string? custom = null, bool directives = false) => new(
        useDefault, DefaultOrigin, custom, useDefault ? DefaultOrigin : custom!, null, 60, directives, InstallationKey, "Mac Studio",
        new DateTime(2026, 12, 5, 9, 0, 0, DateTimeKind.Utc));

    private static ManagerStatusView Status(
        ManagerSyncConnectionStatus status = ManagerSyncConnectionStatus.Connected,
        string? lastError = null,
        IReadOnlyList<string>? capabilities = null,
        bool directives = false) => new(
        status,
        null,
        "Mac Studio",
        InstallationKey,
        DefaultOrigin,
        true,
        new DateTime(2026, 12, 5, 10, 0, 0, DateTimeKind.Utc),
        new DateTime(2026, 12, 5, 10, 1, 0, DateTimeKind.Utc),
        new DateTime(2026, 12, 5, 10, 2, 0, DateTimeKind.Utc),
        2,
        [new ManagerHeldRecordView(ManagerSyncEntityType.Projects, HeldProject, HeldReason, "Shop")],
        1,
        lastError,
        lastError is null ? null : new DateTime(2026, 12, 5, 10, 3, 0, DateTimeKind.Utc),
        capabilities ?? [],
        null,
        directives,
        true);

    private static (ManagerScreen Screen, FakeConsoleInteraction Console, RecordingBrowserLauncher Browser, FakeSignInClock Clock) Create(
        FakeApi api, IEnumerable<string> selections)
    {
        var console = new FakeConsoleInteraction([], selections);
        var browser = new RecordingBrowserLauncher();
        var clock = new FakeSignInClock();
        return (new ManagerScreen(CliSessions.Create(api, console), browser, clock.Wait()), console, browser, clock);
    }

    private static string Body(FakeApi api, string method, string path) => api.Sent(method, path).Single().Body!;

    [Fact]
    public void StatusInTitleAndLines()
    {
        var api = new FakeApi()
            .On("GET", "/api/manager/status", Status(lastError: "Manager answered 503; retrying."))
            .On("GET", "/api/manager/settings", Settings());
        var (screen, console, _, _) = Create(api, [ManagerScreen.Back]);

        screen.Run();

        Assert.Equal("DevCraft Manager - Connected", console.SelectTitles[0]);
        Assert.Equal(ManagerScreen.Choices, console.SelectChoices[0]);
        string text = string.Join(Environment.NewLine, console.StatusMessages);
        Assert.Contains($"Server: {DefaultOrigin} (default)", text);
        Assert.Contains($"Installation: Mac Studio ({InstallationKey})", text);
        Assert.Contains("Account: not reported by Manager", text);
        Assert.Contains("Last push:", text);
        Assert.Contains("Last pull:", text);
        Assert.Contains("Next attempt:", text);
        Assert.Contains("Pending directives: 2", text);
        Assert.Contains("Remote directives: off here, on in Manager", text);
        Assert.Contains($"Projects Shop ({HeldProject}): {HeldReason}", text);
        Assert.Contains("Last error: Manager answered 503; retrying.", text);
        Assert.DoesNotContain("token", text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void CustomOriginIsFlaggedInTheStatus()
    {
        var custom = Status() with { EffectiveOrigin = "https://other.example", UseDefaultOrigin = false, IsCustomOrigin = true };
        var api = new FakeApi()
            .On("GET", "/api/manager/status", custom)
            .On("GET", "/api/manager/settings", Settings(false, "https://other.example"));
        var (screen, console, _, _) = Create(api, [ManagerScreen.Back]);

        screen.Run();

        string text = string.Join(Environment.NewLine, console.StatusMessages);
        Assert.Contains($"Warning: {ManagerScreen.CustomOriginWarning}", text);
    }

    [Fact]
    public void DefaultOriginHasNoCustomOriginWarning()
    {
        var api = new FakeApi()
            .On("GET", "/api/manager/status", Status())
            .On("GET", "/api/manager/settings", Settings());
        var (screen, console, _, _) = Create(api, [ManagerScreen.Back]);

        screen.Run();

        Assert.DoesNotContain(ManagerScreen.CustomOriginWarning, string.Join(Environment.NewLine, console.StatusMessages));
    }

    [Fact]
    public void OlderServiceSaysManagerIsNotSupported()
    {
        var api = new FakeApi().On("GET", "/api/manager/status", new { error = "Not found." }, HttpStatusCode.NotFound);
        var (screen, console, _, _) = Create(api, []);

        screen.Run();

        Assert.Contains(ManagerScreen.NotSupported, console.StatusMessages);
        Assert.Empty(console.SelectTitles);
    }

    [Fact]
    public void EditSettingsUsesPrefilledFormAndSendsOnlyChanges()
    {
        var api = new FakeApi()
            .On("GET", "/api/manager/settings", Settings())
            .On("PUT", "/api/manager/settings", new ManagerSettingsSaveResponse(true, false, Settings()));
        var (screen, console, _, _) = Create(api, []);
        console.EnqueueFieldEdit(new Dictionary<string, string>
        {
            ["useDefault"] = "yes",
            ["customOrigin"] = "",
            ["clientIdOverride"] = "",
            ["intervalSeconds"] = "120",
            ["installationName"] = "Mac Studio",
        });

        screen.EditSettings();

        Assert.Empty(console.AskPrompts);
        var fields = Assert.Single(console.FieldEditFields).ToDictionary(f => f.Key, f => f.InitialValue);
        Assert.Equal("yes", fields["useDefault"]);
        Assert.Equal("", fields["customOrigin"]);
        Assert.Equal("", fields["clientIdOverride"]);
        Assert.Equal("60", fields["intervalSeconds"]);
        Assert.Equal("Mac Studio", fields["installationName"]);
        Assert.Contains(DefaultOrigin, console.FieldEditTitles[0]);
        var body = JsonDocument.Parse(Body(api, "PUT", "/api/manager/settings")).RootElement;
        Assert.Equal(120, body.GetProperty("intervalSeconds").GetInt32());
        Assert.Equal(JsonValueKind.Null, body.GetProperty("useDefaultOrigin").ValueKind);
        Assert.Equal(JsonValueKind.Null, body.GetProperty("customOrigin").ValueKind);
        Assert.Equal(JsonValueKind.Null, body.GetProperty("installationName").ValueKind);
        Assert.Equal(JsonValueKind.Null, body.GetProperty("directivesEnabled").ValueKind);
        Assert.Contains("Manager settings saved.", console.StatusMessages);
    }

    [Fact]
    public void UrlChangeAsksFirstAndSaysToConnectAgain()
    {
        var api = new FakeApi()
            .On("GET", "/api/manager/settings", Settings())
            .On("PUT", "/api/manager/settings", new ManagerSettingsSaveResponse(true, true, Settings(false, "https://manager.example.com")));
        var (screen, console, _, _) = Create(api, ["Yes"]);
        console.EnqueueFieldEdit(new Dictionary<string, string>
        {
            ["useDefault"] = "no",
            ["customOrigin"] = "https://manager.example.com",
            ["clientIdOverride"] = "",
            ["intervalSeconds"] = "60",
            ["installationName"] = "Mac Studio",
        });

        screen.EditSettings();

        Assert.Contains(console.SelectTitles, t => t.Contains(ManagerScreen.UrlChangeWarning));
        var body = JsonDocument.Parse(Body(api, "PUT", "/api/manager/settings")).RootElement;
        Assert.False(body.GetProperty("useDefaultOrigin").GetBoolean());
        Assert.Equal("https://manager.example.com", body.GetProperty("customOrigin").GetString());
        Assert.Contains(ManagerScreen.OriginChangedNotice, console.StatusMessages);
    }

    [Fact]
    public void UrlChangeDeclinedSendsNothing()
    {
        var api = new FakeApi().On("GET", "/api/manager/settings", Settings());
        var (screen, console, _, _) = Create(api, ["No"]);
        console.EnqueueFieldEdit(new Dictionary<string, string>
        {
            ["useDefault"] = "no",
            ["customOrigin"] = "https://manager.example.com",
            ["clientIdOverride"] = "",
            ["intervalSeconds"] = "60",
            ["installationName"] = "Mac Studio",
        });

        screen.EditSettings();

        Assert.Empty(api.Sent("PUT", "/api/manager/settings"));
    }

    [Fact]
    public void InvalidUrlShowsTheServiceErrorAndReopensTheFormWithTheEnteredValues()
    {
        var puts = 0;
        var api = new FakeApi()
            .On("GET", "/api/manager/settings", Settings())
            .On("PUT", "/api/manager/settings", _ => ++puts == 1
                ? (HttpStatusCode.BadRequest, "{\"error\":\"The Manager URL must be an absolute HTTPS URL.\"}")
                : (HttpStatusCode.OK, JsonSerializer.Serialize(new ManagerSettingsSaveResponse(true, false, Settings()), DevCraftApiClient.Json)));
        var (screen, console, _, _) = Create(api, ["Yes"]);
        console.EnqueueFieldEdit(new Dictionary<string, string>
        {
            ["useDefault"] = "no",
            ["customOrigin"] = "http://insecure.example.com",
            ["clientIdOverride"] = "",
            ["intervalSeconds"] = "60",
            ["installationName"] = "Mac Studio",
        });
        console.EnqueueFieldEdit(new Dictionary<string, string>(), saved: false);

        screen.EditSettings();

        Assert.Contains("The Manager URL must be an absolute HTTPS URL.", console.StatusMessages);
        Assert.Equal(2, console.FieldEditFields.Count);
        Assert.Equal("http://insecure.example.com", console.FieldEditFields[1].Single(f => f.Key == "customOrigin").InitialValue);
        Assert.Equal("no", console.FieldEditFields[1].Single(f => f.Key == "useDefault").InitialValue);
    }

    [Fact]
    public void BadIntervalIsCaughtBeforeSending()
    {
        var api = new FakeApi().On("GET", "/api/manager/settings", Settings());
        var (screen, console, _, _) = Create(api, []);
        console.EnqueueFieldEdit(new Dictionary<string, string>
        {
            ["useDefault"] = "yes",
            ["customOrigin"] = "",
            ["clientIdOverride"] = "",
            ["intervalSeconds"] = "5",
            ["installationName"] = "Mac Studio",
        });
        console.EnqueueFieldEdit(new Dictionary<string, string>(), saved: false);

        screen.EditSettings();

        Assert.Contains(ManagerScreen.InvalidInterval, console.StatusMessages);
        Assert.Empty(api.Sent("PUT", "/api/manager/settings"));
    }

    [Fact]
    public void DisconnectConfirmsFirst()
    {
        var api = new FakeApi().On("DELETE", "/api/manager/connection", new ManagerDisconnectResponse(true, false, "Manager was not told about the disconnect: offline."));
        var (screen, console, _, _) = Create(api, ["Yes"]);

        screen.Disconnect();

        Assert.Contains(console.SelectTitles, t => t.Contains(ManagerScreen.DisconnectWarning));
        Assert.Single(api.Sent("DELETE", "/api/manager/connection"));
        Assert.Contains("Disconnected from DevCraft Manager.", console.StatusMessages);
        Assert.Contains("Manager was not told about the disconnect: offline.", console.StatusMessages);
    }

    [Fact]
    public void DisconnectDeclinedSendsNothing()
    {
        var api = new FakeApi();
        var (screen, _, _, _) = Create(api, ["No"]);

        screen.Disconnect();

        Assert.Empty(api.Sent("DELETE", "/api/manager/connection"));
    }

    [Fact]
    public void ConnectOpensBrowserAndWaitsWithTheSharedSignInWait()
    {
        var polls = 0;
        const string url = "https://manage.xelseor.com/oauth/authorize?client_id=c&state=s";
        var api = new FakeApi()
            .On("POST", "/api/manager/connect", new ManagerConnectResponse(url))
            .On("GET", "/api/manager/status", _ => (HttpStatusCode.OK, JsonSerializer.Serialize(
                Status(++polls < 4 ? ManagerSyncConnectionStatus.Connecting : ManagerSyncConnectionStatus.Connected), DevCraftApiClient.Json)));
        var (screen, console, browser, clock) = Create(api, []);

        var outcome = screen.Connect();

        Assert.Equal(SignInOutcome.Connected, outcome);
        Assert.Equal([url], browser.Opened);
        Assert.Contains(console.StatusMessages, m => m.Contains(url));
        Assert.Equal(4, clock.Delays.Count);
        Assert.All(clock.Delays, d => Assert.Equal(SignInWait.PollInterval, d));
        Assert.Contains("Connected to DevCraft Manager.", console.StatusMessages);
    }

    [Fact]
    public void ConnectStopsWaitingWhenTheSignInFails()
    {
        var api = new FakeApi()
            .On("POST", "/api/manager/connect", new ManagerConnectResponse("https://manage.xelseor.com/oauth/authorize"))
            .On("GET", "/api/manager/status", Status(ManagerSyncConnectionStatus.Error, lastError: "Manager refused the sign-in."));
        var (screen, console, _, clock) = Create(api, []);

        var outcome = screen.Connect();

        Assert.Equal(SignInOutcome.Failed, outcome);
        Assert.Single(clock.Delays);
        Assert.Contains(console.StatusMessages, m => m.Contains("Manager refused the sign-in."));
    }

    [Fact]
    public void ConnectRefusedOpensNothing()
    {
        var api = new FakeApi().On("POST", "/api/manager/connect", new { error = "Protected storage is unavailable." }, HttpStatusCode.BadRequest);
        var (screen, console, browser, _) = Create(api, []);

        Assert.Equal(SignInOutcome.NotStarted, screen.Connect());
        Assert.Empty(browser.Opened);
        Assert.Contains("Protected storage is unavailable.", console.StatusMessages);
    }

    [Fact]
    public void ConnectWaitIsCancellable()
    {
        var api = new FakeApi()
            .On("POST", "/api/manager/connect", new ManagerConnectResponse("https://manage.xelseor.com/oauth/authorize"))
            .On("GET", "/api/manager/status", Status(ManagerSyncConnectionStatus.Connecting));
        var (screen, _, _, clock) = Create(api, []);
        clock.CancelAfterDelays = 2;

        Assert.Equal(SignInOutcome.Cancelled, screen.Connect());
        Assert.Equal(2, clock.Delays.Count);
    }

    [Fact]
    public void SyncNowPostsSync()
    {
        var api = new FakeApi().On("POST", "/api/manager/sync", new { ok = true }, HttpStatusCode.Accepted);
        var (screen, console, _, _) = Create(api, []);

        screen.SyncNow();

        Assert.Single(api.Sent("POST", "/api/manager/sync"));
        Assert.Contains(ManagerScreen.SyncRequested, console.StatusMessages);
    }

    [Fact]
    public void ReconcileWithoutCapabilityExplainsAndSendsNothing()
    {
        var api = new FakeApi().On("GET", "/api/manager/status", Status());
        var (screen, console, _, _) = Create(api, []);

        screen.Reconcile();

        Assert.Empty(api.Sent("POST", "/api/manager/reconcile"));
        Assert.Contains(ManagerScreen.ReconcileUnavailable, console.StatusMessages);
    }

    [Fact]
    public void ReconcileWithCapabilityPostsAndShowsARefusal()
    {
        var api = new FakeApi()
            .On("GET", "/api/manager/status", Status(capabilities: [ManagerScreen.SafeFullSyncCapability]))
            .On("POST", "/api/manager/reconcile", new { ok = false, error = "Reconcile needs a newer Manager (WI-129)" }, HttpStatusCode.Conflict);
        var (screen, console, _, _) = Create(api, []);

        screen.Reconcile();

        Assert.Single(api.Sent("POST", "/api/manager/reconcile"));
        Assert.Contains("Reconcile needs a newer Manager (WI-129)", console.StatusMessages);
    }

    [Fact]
    public void DirectivesOptInShowsTheUiWarningAndAsks()
    {
        var api = new FakeApi()
            .On("GET", "/api/manager/settings", Settings())
            .On("PUT", "/api/manager/settings", new ManagerSettingsSaveResponse(true, false, Settings(directives: true)));
        var (screen, console, _, _) = Create(api, ["Yes"]);

        screen.ToggleDirectives();

        // Review N9: the warning is shown once, in the question, not printed again above it.
        Assert.DoesNotContain(ManagerScreen.DirectivesWarning, console.StatusMessages);
        Assert.Single(console.SelectTitles, t => t.Contains(ManagerScreen.DirectivesWarning));
        var body = JsonDocument.Parse(Body(api, "PUT", "/api/manager/settings")).RootElement;
        Assert.True(body.GetProperty("directivesEnabled").GetBoolean());
    }

    [Fact]
    public void DirectivesOptInDeclinedSendsNothing()
    {
        var api = new FakeApi().On("GET", "/api/manager/settings", Settings());
        var (screen, _, _, _) = Create(api, ["No"]);

        screen.ToggleDirectives();

        Assert.Empty(api.Sent("PUT", "/api/manager/settings"));
    }

    [Fact]
    public void DirectivesOptOutSendsFalse()
    {
        var api = new FakeApi()
            .On("GET", "/api/manager/settings", Settings(directives: true))
            .On("PUT", "/api/manager/settings", new ManagerSettingsSaveResponse(true, false, Settings()));
        var (screen, _, _, _) = Create(api, ["Yes"]);

        screen.ToggleDirectives();

        var body = JsonDocument.Parse(Body(api, "PUT", "/api/manager/settings")).RootElement;
        Assert.False(body.GetProperty("directivesEnabled").GetBoolean());
    }

    [Fact]
    public void ReachableFromDevCraftSettings()
    {
        Assert.Contains(SettingsMenu.Manager, SettingsMenu.Entries);
        Assert.True(Array.IndexOf([.. SettingsMenu.Entries], SettingsMenu.Manager) == Array.IndexOf([.. SettingsMenu.Entries], SettingsMenu.Trello) + 1);
    }

    [Fact]
    public void OriginChangedNoticeMatchesTheUiPanelWording()
    {
        Assert.Equal(
            "The Manager URL changed and the connection was reset. Connect again to sign in to the new Manager.",
            ManagerScreen.OriginChangedNotice);
    }

    /// <summary>Review N9: the CLI uses the UI panel's status labels (manager-status.component.ts).</summary>
    [Theory]
    [InlineData(ManagerSyncConnectionStatus.NotConnected, "Not connected")]
    [InlineData(ManagerSyncConnectionStatus.Connecting, "Connecting")]
    [InlineData(ManagerSyncConnectionStatus.Connected, "Connected")]
    [InlineData(ManagerSyncConnectionStatus.ReconnectRequired, "Reconnect required")]
    [InlineData(ManagerSyncConnectionStatus.Disconnected, "Disconnected by Manager")]
    [InlineData(ManagerSyncConnectionStatus.Disabled, "Disabled by Manager")]
    [InlineData(ManagerSyncConnectionStatus.Error, "Error")]
    public void StatusLabelsMatchTheUiPanel(ManagerSyncConnectionStatus status, string label) =>
        Assert.Equal(label, ManagerScreen.Label(status));

    /// <summary>
    /// Review N10: when the service's 10-minute sign-in window ends first it restores the previous Connected status with
    /// the timeout as the last error; the CLI reports that outcome, not "Connected".
    /// </summary>
    [Fact]
    public void ConnectReportsTheServiceTimeoutWhenThePreviousConnectionIsRestored()
    {
        const string expired = "The sign-in was not completed within 10 minutes. Select Connect to try again.";
        var polls = 0;
        var api = new FakeApi()
            .On("POST", "/api/manager/connect", new ManagerConnectResponse("https://manage.xelseor.com/oauth/authorize"))
            .On("GET", "/api/manager/status", _ => (HttpStatusCode.OK, JsonSerializer.Serialize(
                ++polls < 3 ? Status(ManagerSyncConnectionStatus.Connecting) : Status(ManagerSyncConnectionStatus.Connected, lastError: expired),
                DevCraftApiClient.Json)));
        var (screen, console, _, _) = Create(api, []);

        var outcome = screen.Connect();

        Assert.Equal(SignInOutcome.Failed, outcome);
        Assert.DoesNotContain("Connected to DevCraft Manager.", console.StatusMessages);
        Assert.Contains(console.StatusMessages, m => m.Contains(expired));
    }

    /// <summary>Review N10: when the CLI's own window ends first, it reads the status once more and reports what it finds.</summary>
    [Fact]
    public void ConnectTimeoutRereadsTheStatusBeforeReporting()
    {
        // The wait polls once per interval for the whole limit; the sign-in lands just after its last poll.
        var pollsInWindow = (int)(SignInWait.Limit / SignInWait.PollInterval);
        var polls = 0;
        var api = new FakeApi()
            .On("POST", "/api/manager/connect", new ManagerConnectResponse("https://manage.xelseor.com/oauth/authorize"))
            .On("GET", "/api/manager/status", _ => (HttpStatusCode.OK, JsonSerializer.Serialize(
                Status(++polls > pollsInWindow ? ManagerSyncConnectionStatus.Connected : ManagerSyncConnectionStatus.Connecting),
                DevCraftApiClient.Json)));
        var (screen, console, _, _) = Create(api, []);

        var outcome = screen.Connect();

        Assert.Equal(SignInOutcome.Connected, outcome);
        Assert.Contains("Connected to DevCraft Manager.", console.StatusMessages);
    }

    /// <summary>Review N8: the seam is the constructor; the clock, sleep and cancel members are not public API.</summary>
    [Fact]
    public void SignInWaitExposesOnlyPollUntil()
    {
        var methods = typeof(SignInWait).GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.DeclaredOnly);

        Assert.Equal(["PollUntil"], methods.Select(m => m.Name));
    }
}
