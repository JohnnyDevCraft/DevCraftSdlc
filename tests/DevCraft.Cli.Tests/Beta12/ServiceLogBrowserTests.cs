using DevCraft.Cli.Navigation;
using DevCraft.Cli.Settings;

namespace DevCraft.Cli.Tests.Beta12;

/// <summary>Beta 12 TEST-063 (CLI part): the service log browser's date, filters, sort, paging and detail view.</summary>
public sealed class ServiceLogBrowserTests
{
    private static readonly Guid First = Guid.Parse("11111111-1111-1111-1111-111111111111");

    private static object Page(int total, int page, int pageSize) => new
    {
        total,
        page,
        pageSize,
        items = new object[]
        {
            new
            {
                id = First,
                start = "2026-12-01T10:00:00Z",
                end = "2026-12-01T10:00:05Z",
                level = "Error",
                category = "Agents",
                action = "launch",
                message = "Agent failed to start",
                exception = "System.InvalidOperationException: boom",
                relatedIds = new Dictionary<string, string> { ["featureId"] = "f-1" },
                agent = new { shell = "/bin/zsh", command = "claude -p", resolvedPath = "/usr/bin/claude", workingDirectory = "/repo", childPath = "/usr/bin", exitCode = 2, timedOut = false, output = "agent output text", runLog = "/logs/run.log" },
            },
        },
    };

    private static FakeApi Api(int total = 120) => new FakeApi()
        .On("GET", "/api/service-log/dates", new[] { "2026-12-02", "2026-12-01" })
        .On("GET", "/api/service-log?*", Page(total, 1, 50));

    [Fact]
    public void DateLevelTextSortPaging()
    {
        var api = Api();
        var console = new FakeConsoleInteraction([], ["2026-12-01"]);
        console.EnqueueNavigation(NavigationIntent.Filter);
        console.EnqueueFieldEdit(new Dictionary<string, string>
        {
            ["level"] = "warning",
            ["contains"] = "agent failed",
            ["sort"] = "level",
            ["desc"] = "no",
            ["pageSize"] = "100",
        });
        console.EnqueueNavigation(NavigationIntent.Open, ServiceLogBrowser.NextPage);
        console.EnqueueNavigation(NavigationIntent.Toggle);
        console.EnqueueNavigation(NavigationIntent.Back);

        new ServiceLogBrowser(CliSessions.Create(api, console)).Run();

        var queries = api.Sent("GET", "/api/service-log?").Select(r => r.Path).ToList();
        Assert.Equal("/api/service-log?date=2026-12-01&desc=true&page=1&pageSize=50", queries[0]);
        Assert.Equal("/api/service-log?date=2026-12-01&level=Warning&contains=agent%20failed&sort=level&desc=false&page=1&pageSize=100", queries[1]);
        Assert.Equal("/api/service-log?date=2026-12-01&level=Warning&contains=agent%20failed&sort=level&desc=false&page=2&pageSize=100", queries[2]);
        Assert.Equal("/api/service-log?date=2026-12-01&level=Warning&contains=agent%20failed&sort=level&desc=true&page=1&pageSize=100", queries[3]);
        Assert.Equal(["2026-12-02", "2026-12-01"], console.SelectChoices[0]);
    }

    [Fact]
    public void PageSizeCappedAt500()
    {
        var api = Api();
        var console = new FakeConsoleInteraction([], ["2026-12-02"]);
        console.EnqueueNavigation(NavigationIntent.Filter);
        console.EnqueueFieldEdit(new Dictionary<string, string> { ["pageSize"] = "1000" });

        new ServiceLogBrowser(CliSessions.Create(api, console)).Run();

        Assert.EndsWith("pageSize=500", api.Sent("GET", "/api/service-log?").Last().Path);
        Assert.Contains(console.StatusMessages, m => m.Contains("500"));
    }

    [Fact]
    public void InvalidLevelReopensFilter()
    {
        var api = Api();
        var console = new FakeConsoleInteraction([], ["2026-12-02"]);
        console.EnqueueNavigation(NavigationIntent.Filter);
        console.EnqueueFieldEdit(new Dictionary<string, string> { ["level"] = "Loud" });
        console.EnqueueFieldEdit(new Dictionary<string, string> { ["level"] = "Error" });

        new ServiceLogBrowser(CliSessions.Create(api, console)).Run();

        Assert.Equal(2, console.FieldEditTitles.Count);
        Assert.Contains("level=Error", api.Sent("GET", "/api/service-log?").Last().Path);
        Assert.DoesNotContain(api.Requests, r => r.Path.Contains("Loud"));
    }

    [Fact]
    public void DetailView()
    {
        var api = Api(total: 1);
        var console = new FakeConsoleInteraction([], ["2026-12-02"]);
        console.EnqueueNavigation(NavigationIntent.Open, First.ToString());

        new ServiceLogBrowser(CliSessions.Create(api, console)).Run();

        var list = console.NavigationOptions[0];
        Assert.Contains(list.Items, i => i.Id == First.ToString() && i.Label.Contains("Error") && i.Label.Contains("Agents") && i.Label.Contains("Agent failed to start"));
        Assert.DoesNotContain(list.Items, i => i.Id == ServiceLogBrowser.NextPage);
        var detail = string.Join('\n', console.StatusMessages);
        foreach (var text in new[] { "System.InvalidOperationException: boom", "claude -p", "/repo", "agent output text", "Exit code: 2", "featureId=f-1", "/logs/run.log" })
        {
            Assert.Contains(text, detail);
        }
    }

    [Fact]
    public void NoLogFilesSaysSo()
    {
        var api = new FakeApi().On("GET", "/api/service-log/dates", Array.Empty<string>());
        var console = new FakeConsoleInteraction([]);

        new ServiceLogBrowser(CliSessions.Create(api, console)).Run();

        Assert.Contains(console.StatusMessages, m => m.Contains("No service log"));
        Assert.Empty(api.Sent("GET", "/api/service-log?"));
    }
}
