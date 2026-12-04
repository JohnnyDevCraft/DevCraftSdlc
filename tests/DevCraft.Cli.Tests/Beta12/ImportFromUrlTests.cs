using System.Text.Json.Nodes;
using DevCraft.Cli.WorkItems;
using DevCraft.Core.Configuration;

namespace DevCraft.Cli.Tests.Beta12;

/// <summary>Beta 12 TEST-028: Work Items > Import from URL (R3.9, TASK-039).</summary>
public sealed class ImportFromUrlTests
{
    private static (FakeApi Api, DevCraft.Core.Domain.AgentSystem Preferred) Service(Guid workItemId)
    {
        var last = TestData.System("Codex", models: ["gpt"]);
        var preferred = TestData.System("Claude Code", models: ["sonnet", "opus"]);
        var settings = new AppConfig();
        settings.Assist.LastAgent = new BuiltInAgentSettings { System = "Codex", Model = "gpt" };
        settings.BuiltInAgents = new BuiltInAgentSettings { System = "Claude Code", Model = "opus", ThinkingLevel = "high" };
        var api = new FakeApi()
            .On("GET", "/api/agent-systems", new[] { last, preferred })
            .On("GET", "/api/settings", settings)
            .On("POST", "/api/workitems/import-url", new { workItemId, runId = Guid.NewGuid() });
        return (api, preferred);
    }

    [Fact]
    public void EmptySettingsBodyReportedNotThrown()
    {
        var (api, _) = Service(Guid.NewGuid());
        api.On("GET", "/api/settings", "");
        var console = new FakeConsoleInteraction(["https://jira.test/browse/PROJ-9"], ["Jira"]);

        new WorkItemImportFromUrl(CliSessions.Create(api, console)).Run();

        Assert.Empty(api.Sent("POST", "/api/workitems/import-url"));
        Assert.Contains(console.StatusMessages, m => m.Contains("no settings", StringComparison.Ordinal));
    }

    [Fact]
    public void SendsIdsAndPreselectsBuiltIn()
    {
        var (api, preferred) = Service(Guid.NewGuid());
        var console = new FakeConsoleInteraction(["https://jira.test/browse/PROJ-9"], ["Jira"]);
        var session = CliSessions.Create(api, console);
        session.Screens.OpenWorkItem = (_, _) => { };

        new WorkItemImportFromUrl(session).Run();

        Assert.Contains(WorkItemImportFromUrl.AutomationNote, console.StatusMessages);
        Assert.Equal(new[] { "ADO", "Jira", "Trello" }, console.SelectChoices[0]);
        Assert.Equal("Claude Code", console.SelectChoices[1][0]);
        Assert.Equal("opus", console.SelectChoices[2][0]);
        Assert.Equal("high", console.SelectChoices[3][0]);
        var body = JsonNode.Parse(api.Sent("POST", "/api/workitems/import-url").Single().Body!)!;
        Assert.Equal("Jira", body["system"]!.GetValue<string>());
        Assert.Equal("https://jira.test/browse/PROJ-9", body["url"]!.GetValue<string>());
        Assert.Equal(preferred.Id, body["agentSystemId"]!.GetValue<Guid>());
        Assert.Equal(preferred.Models.Single(m => m.Value == "opus").Id, body["modelId"]!.GetValue<Guid>());
        Assert.Equal(preferred.ThinkingLevels.Single(t => t.Value == "high").Id, body["thinkingLevelId"]!.GetValue<Guid>());
    }

    [Fact]
    public void OpensReturnedWorkItem()
    {
        var workItemId = Guid.NewGuid();
        var (api, _) = Service(workItemId);
        var console = new FakeConsoleInteraction(["https://trello.test/c/abc"], ["Trello"]);
        var session = CliSessions.Create(api, console);
        Guid? opened = null;
        session.Screens.OpenWorkItem = (_, id) => opened = id;

        new WorkItemImportFromUrl(session).Run();

        Assert.Equal(workItemId, opened);
    }

    [Fact]
    public void RejectsNonHttpUrlWithoutSending()
    {
        var (api, _) = Service(Guid.NewGuid());
        var console = new FakeConsoleInteraction(["ftp://nope"], ["ADO"]);

        new WorkItemImportFromUrl(CliSessions.Create(api, console)).Run();

        Assert.Contains(WorkItemImportFromUrl.BadUrl, console.StatusMessages);
        Assert.Empty(api.Sent("POST", "/api/workitems/import-url"));
    }
}
