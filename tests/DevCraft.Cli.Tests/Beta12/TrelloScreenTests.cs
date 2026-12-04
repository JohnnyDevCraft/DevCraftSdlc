using System.Net;
using System.Text.Json;
using DevCraft.Cli.Navigation;
using DevCraft.Cli.Settings;

namespace DevCraft.Cli.Tests.Beta12;

/// <summary>Beta 12 TEST-065: Trello connect, the 2-second sign-in poll with its 10-minute limit, and watchers.</summary>
public sealed class TrelloScreenTests
{
    private const string Key = "0123456789abcdef0123456789ABCDEF";
    private static readonly Guid WatcherId = Guid.Parse("22222222-2222-2222-2222-222222222222");

    private static readonly object Watcher = new
    {
        id = WatcherId,
        boardId = "b1",
        boardName = "Roadmap",
        intakeListId = "l1",
        intakeListName = "Inbox",
        importedListId = "l2",
        importedListName = "Imported",
        intervalSeconds = 60,
        autoReady = false,
        dateCreated = "2026-12-01T00:00:00Z",
        lastRun = (string?)null,
        lastImported = 0,
        totalImported = 3,
        lastError = (string?)null,
        failedCards = 1,
    };

    private static object Status(bool connected, bool hasKey = true, string? username = null) =>
        new { hasApiKey = hasKey, connected, username, error = (string?)null };

    private static (TrelloScreen Screen, FakeConsoleInteraction Console, RecordingBrowserLauncher Browser, FakeSignInClock Clock) Create(
        FakeApi api, IEnumerable<string> answers, IEnumerable<string> selections)
    {
        var console = new FakeConsoleInteraction(answers, selections);
        var browser = new RecordingBrowserLauncher();
        var clock = new FakeSignInClock();
        return (new TrelloScreen(CliSessions.Create(api, console), browser, clock.Wait()), console, browser, clock);
    }

    [Fact]
    public void ConnectOpensBrowserAndPolls()
    {
        var polls = 0;
        var api = new FakeApi()
            .On("POST", "/api/trello/connect", new { authorizeUrl = "https://trello.com/1/authorize?key=x&return_url=cb" })
            .On("GET", "/api/trello/connection", _ => (HttpStatusCode.OK, JsonSerializer.Serialize(++polls < 4 ? Status(false, hasKey: false) : Status(true, username: "jd"))));
        var (screen, console, browser, clock) = Create(api, [Key], []);

        var outcome = screen.Connect();

        Assert.Equal(TrelloSignInOutcome.Connected, outcome);
        var connect = Assert.Single(api.Sent("POST", "/api/trello/connect"));
        Assert.Contains(Key, connect.Body);
        Assert.Equal(["https://trello.com/1/authorize?key=x&return_url=cb"], browser.Opened);
        Assert.Contains(console.StatusMessages, m => m.Contains("https://trello.com/1/authorize?key=x&return_url=cb"));
        Assert.All(clock.Delays, d => Assert.Equal(TimeSpan.FromSeconds(2), d));
        Assert.Contains(console.StatusMessages, m => m == "Connected to Trello as jd.");
        Assert.DoesNotContain(console.StatusMessages, m => m.Contains(Key));
    }

    [Fact]
    public void SavedKeyIsReusedWithNullKey()
    {
        var api = new FakeApi()
            .On("POST", "/api/trello/connect", new { authorizeUrl = "https://trello.com/auth" })
            .On("GET", "/api/trello/connection", Status(true, username: "jd"));
        var (screen, console, _, _) = Create(api, [], [TrelloScreen.UseSavedKey]);

        screen.Connect();

        Assert.Contains("\"apiKey\":null", api.Sent("POST", "/api/trello/connect").Single().Body);
        Assert.Empty(console.AskPrompts);
    }

    [Fact]
    public void InvalidKeyIsRefusedWithoutCallingTheService()
    {
        var api = new FakeApi().On("GET", "/api/trello/connection", Status(false, hasKey: false));
        var (screen, console, browser, _) = Create(api, ["too-short"], []);

        screen.Connect();

        Assert.Empty(api.Sent("POST", "/api/trello/connect"));
        Assert.Empty(browser.Opened);
        Assert.Contains("The Trello API key is 32 letters and digits.", console.StatusMessages);
    }

    [Fact]
    public void PollTimesOutAfterTenMinutes()
    {
        var api = new FakeApi()
            .On("POST", "/api/trello/connect", new { authorizeUrl = "https://trello.com/auth" })
            .On("GET", "/api/trello/connection", Status(false, hasKey: false));
        var (screen, console, _, clock) = Create(api, [Key], []);

        var outcome = screen.Connect();

        Assert.Equal(TrelloSignInOutcome.TimedOut, outcome);
        Assert.Equal(TimeSpan.FromMinutes(10), clock.Delays.Aggregate(TimeSpan.Zero, (sum, d) => sum + d));
        Assert.Equal(300, clock.Delays.Count);
        Assert.Contains("Trello sign-in timed out. Connect again to retry.", console.StatusMessages);
    }

    [Fact]
    public void CancelStops()
    {
        var api = new FakeApi()
            .On("POST", "/api/trello/connect", new { authorizeUrl = "https://trello.com/auth" })
            .On("GET", "/api/trello/connection", Status(false, hasKey: false));
        var (screen, console, _, clock) = Create(api, [Key], []);
        clock.CancelAfterDelays = 3;

        var outcome = screen.Connect();

        Assert.Equal(TrelloSignInOutcome.Cancelled, outcome);
        Assert.Equal(3, clock.Delays.Count);
        Assert.Contains(console.StatusMessages, m => m.Contains("cancelled", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void ReconnectWaitsForTheNewAccount()
    {
        var polls = 0;
        var api = new FakeApi()
            .On("POST", "/api/trello/connect", new { authorizeUrl = "https://trello.com/auth" })
            .On("GET", "/api/trello/connection", _ => (HttpStatusCode.OK, JsonSerializer.Serialize(++polls < 4 ? Status(true, username: "old") : Status(true, username: "new"))));
        var (screen, console, _, clock) = Create(api, [], [TrelloScreen.UseSavedKey]);

        Assert.Equal(TrelloSignInOutcome.Connected, screen.Connect());
        Assert.NotEmpty(clock.Delays);
        Assert.Contains("Connected to Trello as new.", console.StatusMessages);
    }

    [Fact]
    public void AddWatcherShowsAutoReadyWarning()
    {
        var api = new FakeApi()
            .On("GET", "/api/trello/connection", Status(true, username: "jd"))
            .On("GET", "/api/trello/boards", new[] { new { id = "b1", name = "Roadmap" } })
            .On("GET", "/api/trello/boards/b1/lists", new[] { new { id = "l1", name = "Inbox" }, new { id = "l2", name = "Imported" } })
            .On("POST", "/api/watchers/trello", Watcher, HttpStatusCode.Created);
        var (screen, console, _, _) = Create(api, [], ["Roadmap", "Inbox", "Imported", "Yes"]);
        console.EnqueueFieldEdit(new Dictionary<string, string> { ["intervalSeconds"] = "120", ["autoReady"] = "yes" });

        screen.AddWatcher();

        Assert.Contains(TrelloScreen.AutoReadyWarning, console.StatusMessages);
        Assert.Contains(console.SelectTitles, t => t.Contains(TrelloScreen.AutoReadyWarning));
        Assert.Equal(["Imported"], console.SelectChoices[2]);
        var body = JsonDocument.Parse(api.Sent("POST", "/api/watchers/trello").Single().Body!).RootElement;
        Assert.Equal("b1", body.GetProperty("boardId").GetString());
        Assert.Equal("l1", body.GetProperty("intakeListId").GetString());
        Assert.Equal("l2", body.GetProperty("importedListId").GetString());
        Assert.Equal(120, body.GetProperty("intervalSeconds").GetInt32());
        Assert.True(body.GetProperty("autoReady").GetBoolean());
        Assert.Contains("Trello watcher added.", console.StatusMessages);
    }

    [Fact]
    public void AutoReadyDeclinedAddsNothing()
    {
        var api = new FakeApi()
            .On("GET", "/api/trello/connection", Status(true, username: "jd"))
            .On("GET", "/api/trello/boards", new[] { new { id = "b1", name = "Roadmap" } })
            .On("GET", "/api/trello/boards/b1/lists", new[] { new { id = "l1", name = "Inbox" }, new { id = "l2", name = "Imported" } });
        var (screen, console, _, _) = Create(api, [], ["Roadmap", "Inbox", "Imported", "No"]);
        console.EnqueueFieldEdit(new Dictionary<string, string> { ["intervalSeconds"] = "60", ["autoReady"] = "yes" });

        screen.AddWatcher();

        Assert.Empty(api.Sent("POST", "/api/watchers/trello"));
    }

    [Fact]
    public void IntervalOutOfRangeReopensForm()
    {
        var api = new FakeApi()
            .On("GET", "/api/trello/connection", Status(true, username: "jd"))
            .On("GET", "/api/trello/boards", new[] { new { id = "b1", name = "Roadmap" } })
            .On("GET", "/api/trello/boards/b1/lists", new[] { new { id = "l1", name = "Inbox" }, new { id = "l2", name = "Imported" } })
            .On("POST", "/api/watchers/trello", Watcher, HttpStatusCode.Created);
        var (screen, console, _, _) = Create(api, [], ["Roadmap", "Inbox", "Imported"]);
        console.EnqueueFieldEdit(new Dictionary<string, string> { ["intervalSeconds"] = "5", ["autoReady"] = "no" });
        console.EnqueueFieldEdit(new Dictionary<string, string> { ["intervalSeconds"] = "15", ["autoReady"] = "no" });

        screen.AddWatcher();

        Assert.Contains("The interval must be between 15 and 86400 seconds.", console.StatusMessages);
        Assert.Equal(2, console.FieldEditTitles.Count);
        Assert.Single(api.Sent("POST", "/api/watchers/trello"));
    }

    [Fact]
    public void RemoveConfirms()
    {
        var api = new FakeApi()
            .On("GET", "/api/trello/connection", Status(true, username: "jd"))
            .On("GET", "/api/watchers/trello", new[] { Watcher })
            .On("DELETE", $"/api/watchers/trello/{WatcherId}", "", HttpStatusCode.NoContent);
        var (screen, console, _, _) = Create(api, [], [TrelloScreen.RemoveWatcher, "Yes"]);
        console.EnqueueNavigation(NavigationIntent.Open, WatcherId.ToString());

        screen.Watchers();

        Assert.Contains("Stop watching 'Inbox' on 'Roadmap'? Cards already imported stay as Work Items.", console.SelectTitles);
        Assert.Single(api.Sent("DELETE", $"/api/watchers/trello/{WatcherId}"));
        Assert.Contains(console.NavigationOptions[0].Items, i => i.Id == WatcherId.ToString() && i.Label.Contains("Inbox") && i.Label.Contains("1 card needs a label named after a Project."));
    }

    [Fact]
    public void RemoveDeclinedKeepsWatcher()
    {
        var api = new FakeApi()
            .On("GET", "/api/watchers/trello", new[] { Watcher });
        var (screen, console, _, _) = Create(api, [], [TrelloScreen.RemoveWatcher, "No"]);
        console.EnqueueNavigation(NavigationIntent.Open, WatcherId.ToString());

        screen.Watchers();

        Assert.Empty(api.Sent("DELETE", "/api/watchers/trello/"));
    }

    [Fact]
    public void PollNow()
    {
        var api = new FakeApi()
            .On("GET", "/api/trello/connection", Status(true, username: "jd"))
            .On("POST", "/api/watchers/trello/poll", new[] { Watcher });
        var (screen, console, _, _) = Create(api, [], [TrelloScreen.PollNow, TrelloScreen.Back]);

        screen.Run();

        Assert.Single(api.Sent("POST", "/api/watchers/trello/poll"));
        Assert.Contains(console.StatusMessages, m => m.Contains("Roadmap") && m.Contains("0 / 3"));
    }
}
