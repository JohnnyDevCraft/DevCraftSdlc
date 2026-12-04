using System.Text.Json.Nodes;
using DevCraft.Cli.Assist;
using DevCraft.Cli.Navigation;
using DevCraft.Cli.Situation;
using DevCraft.Core.Automation;
using DevCraft.Core.Configuration;
using DevCraft.Core.Domain;

namespace DevCraft.Cli.Tests.Beta12.Situation;

public sealed class SituationAssistTests
{
    [Theory]
    [InlineData(AssistTargetType.Situation)]
    [InlineData(AssistTargetType.Person)]
    [InlineData(AssistTargetType.LogEntry)]
    [InlineData(AssistTargetType.Summary)]
    public void AssistOnSituationPersonEntrySummarySendsTargetAndNames(AssistTargetType type)
    {
        var person = new Person { FirstName = "Ada", LastName = "Lovelace" };
        var entry = new SALogEntry { Contents = "Stand up" };
        var summary = new LogSummary { SummaryType = SummaryType.Weekly, Contents = "week" };
        var system = TestData.System("Claude Code", models: ["claude-opus-5-5"]);
        var api = new FakeApi()
            .On("GET", "/api/agent-systems", new[] { system })
            .On("GET", "/api/settings", new AppConfig())
            .On("POST", "/api/assist/launch", new { ok = true, launchId = Guid.NewGuid() })
            .On("GET", "/api/people", new[] { person })
            .On("GET", "/api/sa-log", new[] { entry })
            .On("GET", "/api/summaries", new[] { summary })
            .On("GET", "/api/runs", Array.Empty<AgentRun>());
        var agent = new[] { "Claude Code", "claude-opus-5-5", "high" };
        var console = new FakeConsoleInteraction(["What changed this week?"], [AssistAction.Label, .. agent, "Back"]);
        var session = CliSessions.Create(api, console);
        Guid? target = null;

        switch (type)
        {
            case AssistTargetType.Situation:
                new SituationMenu(session, launcher: null).Run();
                break;
            case AssistTargetType.Person:
                console.EnqueueNavigation(NavigationIntent.Open, person.Id.ToString());
                new PeopleScreen(session).Run();
                target = person.Id;
                break;
            case AssistTargetType.LogEntry:
                console.EnqueueNavigation(NavigationIntent.Open, entry.Id.ToString());
                new LogEntriesScreen(session).Run();
                target = entry.Id;
                break;
            default:
                console.EnqueueNavigation(NavigationIntent.Open, summary.Id.ToString());
                new SummariesScreen(session).Run();
                target = summary.Id;
                break;
        }

        var body = JsonNode.Parse(api.Sent("POST", "/api/assist/launch").Single().Body!)!;
        Assert.Equal(type.ToString(), body["targetType"]!.GetValue<string>());
        Assert.Equal(target?.ToString(), body["targetId"]?.GetValue<string>());
        Assert.Equal("Claude Code", body["agentSystem"]!.GetValue<string>());
        Assert.Equal("claude-opus-5-5", body["model"]!.GetValue<string>());
        Assert.Equal("high", body["thinkingLevel"]!.GetValue<string>());
        Assert.Equal("What changed this week?", body["question"]!.GetValue<string>());
    }
}
