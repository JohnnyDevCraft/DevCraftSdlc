using System.Net;
using System.Text.Json;
using DevCraft.Cli.Navigation;
using DevCraft.Cli.Situation;
using DevCraft.Core.Api;
using DevCraft.Core.Configuration;
using DevCraft.Core.Domain;

namespace DevCraft.Cli.Tests.Beta12.Situation;

public sealed class SummarizeFollowTests
{
    private readonly Guid _runId = Guid.NewGuid();

    [Fact]
    public void PollsUntilReported()
    {
        var polls = 0;
        var api = CompletesOnSecondPoll(() => ++polls);
        var console = new FakeConsoleInteraction([], ["Weekly"]);
        var waiter = new FakeRunFollowWaiter();

        SummaryType? completed = new SummarizeScreen(CliSessions.Create(api, console), waiter).Run();

        Assert.Equal(2, polls);
        Assert.Equal(SummaryType.Weekly, completed);
        Assert.All(waiter.Waits, w => Assert.Equal(TimeSpan.FromSeconds(3), w));
        Assert.Contains(console.StatusMessages, m => m.Contains("Completed", StringComparison.Ordinal));
        Assert.Empty(console.NavigationOptions);
    }

    [Fact]
    public void SummariesRelistsLevelInPlace()
    {
        var weekly = new LogSummary { SummaryType = SummaryType.Weekly, Contents = "new weekly" };
        var monthly = new LogSummary { SummaryType = SummaryType.Month, Contents = "a month" };
        var polls = 0;
        var api = CompletesOnSecondPoll(() => ++polls).On("GET", "/api/summaries", new[] { weekly, monthly });
        var console = new FakeConsoleInteraction([], ["Weekly"]);
        console.EnqueueNavigation(NavigationIntent.New);

        new SummariesScreen(CliSessions.Create(api, console), waiter: new FakeRunFollowWaiter()).Run();

        Assert.Equal(2, console.NavigationOptions.Count);
        var relisted = console.NavigationOptions[1];
        Assert.Contains("Weekly", relisted.Title);
        Assert.Equal([weekly.Id.ToString()], relisted.Items.Select(i => i.Id));
    }

    [Fact]
    public void ReportsFailure()
    {
        var api = Started().On("GET", $"/api/runs/{_runId}", new AgentRun { Id = _runId, EndedAt = DateTime.UtcNow, Outcome = AgentRunOutcome.Failed });
        var console = new FakeConsoleInteraction([], ["Weekly"]);

        new SummarizeScreen(CliSessions.Create(api, console), new FakeRunFollowWaiter()).Run();

        Assert.Contains(console.StatusMessages, m => m.Contains("Failed", StringComparison.Ordinal));
        Assert.Empty(console.NavigationOptions);
    }

    [Fact]
    public void NothingToSummarize()
    {
        var api = Settings().On("POST", "/api/situation/summarize", new { nothing = true, level = "Weekly" });
        var console = new FakeConsoleInteraction([], ["Weekly"]);
        var waiter = new FakeRunFollowWaiter();

        new SummarizeScreen(CliSessions.Create(api, console), waiter).Run();

        Assert.Contains(console.StatusMessages, m => m.StartsWith("Nothing to summarize", StringComparison.Ordinal));
        Assert.Empty(waiter.Waits);
    }

    [Fact]
    public void AlreadyRunningIsNormalAnswer()
    {
        var api = Settings().On("POST", "/api/situation/summarize", new { ok = false, error = "A Weekly summary is already running." }, HttpStatusCode.Conflict);
        var console = new FakeConsoleInteraction([], ["Weekly"]);

        new SummarizeScreen(CliSessions.Create(api, console), new FakeRunFollowWaiter()).Run();

        Assert.Contains("A Weekly summary is already running.", console.StatusMessages);
        Assert.DoesNotContain(console.StatusMessages, m => m.Contains("refused", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void CancelStopsPolling()
    {
        var api = Started().On("GET", $"/api/runs/{_runId}", new AgentRun { Id = _runId });
        var console = new FakeConsoleInteraction([], ["Weekly"]);

        new SummarizeScreen(CliSessions.Create(api, console), new FakeRunFollowWaiter { CancelAfter = 0 }).Run();

        Assert.Empty(api.Sent("GET", $"/api/runs/{_runId}"));
        Assert.Contains(console.StatusMessages, m => m.Contains("Stopped following", StringComparison.Ordinal));
    }

    [Fact]
    public void LevelsComeFromTheConfiguredScale()
    {
        var config = new AppConfig();
        config.Situation.Scale = SituationSettings.Sprint;
        var api = new FakeApi().On("GET", "/api/settings", config);
        var console = new FakeConsoleInteraction([], [SummarizeScreen.Back]);

        new SummarizeScreen(CliSessions.Create(api, console), new FakeRunFollowWaiter()).Run();

        Assert.Equal(["Sprint", "Quarterly", "Annually", SummarizeScreen.Back], console.SelectChoices.Single());
        Assert.Empty(api.Sent("POST", "/api/situation/summarize"));
    }

    private FakeApi CompletesOnSecondPoll(Func<int> poll) =>
        Started().On("GET", $"/api/runs/{_runId}", _ =>
        {
            var run = new AgentRun { Id = _runId, Kind = AgentRunKind.Summary };
            if (poll() == 2)
            {
                run.Reported = true;
                run.Outcome = AgentRunOutcome.Completed;
            }

            return (HttpStatusCode.OK, JsonSerializer.Serialize(run, DevCraftApiClient.Json));
        });

    private FakeApi Started() =>
        Settings().On("POST", "/api/situation/summarize", new { runId = _runId, level = "Weekly", sources = 2 }, HttpStatusCode.Accepted);

    private static FakeApi Settings() => new FakeApi().On("GET", "/api/settings", new AppConfig());
}
