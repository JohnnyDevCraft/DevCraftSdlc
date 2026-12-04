using System.Text.Json.Nodes;
using DevCraft.Cli.Assist;
using DevCraft.Core.Automation;
using DevCraft.Core.Configuration;

namespace DevCraft.Cli.Tests.Beta12;

public sealed class AssistActionTests
{
    [Theory]
    [InlineData(AssistTargetType.Feature)]
    [InlineData(AssistTargetType.WorkItem)]
    [InlineData(AssistTargetType.Project)]
    [InlineData(AssistTargetType.Repo)]
    [InlineData(AssistTargetType.Situation)]
    [InlineData(AssistTargetType.Person)]
    [InlineData(AssistTargetType.LogEntry)]
    [InlineData(AssistTargetType.Summary)]
    public void AssistSendsNamesAndValues(AssistTargetType type)
    {
        var system = TestData.System("Claude Code", models: ["claude-opus-5-5"]);
        system.Models[0].Name = "Opus 5.5";
        var api = new FakeApi()
            .On("GET", "/api/agent-systems", new[] { system })
            .On("GET", "/api/settings", new AppConfig())
            .On("POST", "/api/assist/launch", new { ok = true, launchId = Guid.NewGuid() });
        var console = new FakeConsoleInteraction(["Why is this blocked?"], ["Claude Code", "claude-opus-5-5 (Opus 5.5)", "high"]);
        var target = type == AssistTargetType.Situation ? (Guid?)null : Guid.NewGuid();

        new AssistAction(CliSessions.Create(api, console)).Run(type, target);

        var body = JsonNode.Parse(api.Sent("POST", "/api/assist/launch").Single().Body!)!;
        Assert.Equal(type.ToString(), body["targetType"]!.GetValue<string>());
        Assert.Equal(target?.ToString(), body["targetId"]?.GetValue<string>());
        Assert.Equal("Claude Code", body["agentSystem"]!.GetValue<string>());
        Assert.Equal("claude-opus-5-5", body["model"]!.GetValue<string>());
        Assert.Equal("high", body["thinkingLevel"]!.GetValue<string>());
        Assert.Equal("Why is this blocked?", body["question"]!.GetValue<string>());
    }

    [Fact]
    public void EmptyQuestionSendsNothing()
    {
        var api = new FakeApi()
            .On("GET", "/api/agent-systems", new[] { TestData.System("Claude Code") })
            .On("GET", "/api/settings", new AppConfig());
        var console = new FakeConsoleInteraction(["  "]);

        new AssistAction(CliSessions.Create(api, console)).Run(AssistTargetType.Feature, Guid.NewGuid());

        Assert.Empty(api.Sent("POST", "/api/assist/launch"));
    }

    [Fact]
    public void EmptySettingsBodyReportedNotThrown()
    {
        var api = new FakeApi()
            .On("GET", "/api/agent-systems", new[] { TestData.System("Claude Code") })
            .On("GET", "/api/settings", "");
        var console = new FakeConsoleInteraction(["Why is this blocked?"]);

        new AssistAction(CliSessions.Create(api, console)).Run(AssistTargetType.Feature, Guid.NewGuid());

        Assert.Empty(api.Sent("POST", "/api/assist/launch"));
        Assert.Contains(console.StatusMessages, m => m.Contains("no settings", StringComparison.Ordinal));
    }
}
