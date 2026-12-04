using System.Net.Http.Json;
using System.Text.Json.Nodes;
using DevCraft.Cli.Agents;
using DevCraft.Cli.Navigation;
using DevCraft.Core.Domain;
using DevCraft.Service.Tests;

namespace DevCraft.Cli.Tests.Beta12;

/// <summary>TEST-039: Agent Systems rescan, view, configure (a CLI addition) and add model and level (TASK-060).</summary>
public sealed class AgentSystemsScreenTests
{
    [Fact]
    public void RescanShowsSystems()
    {
        var api = new FakeApi()
            .On("POST", "/api/agent-systems/scan", new { found = new[] { "Claude Code" }, missing = new[] { "Codex" } })
            .On("GET", "/api/agent-systems", new[] { TestData.System("Claude Code") });
        var console = new FakeConsoleInteraction([], [AgentSystemsScreen.Rescan, "Back"]);

        new AgentSystemsScreen(CliSessions.Create(api, console)).Run();

        Assert.Single(api.Sent("POST", "/api/agent-systems/scan"));
        Assert.Contains(console.StatusMessages, m => m.Contains("Found: Claude Code", StringComparison.Ordinal) && m.Contains("Missing: Codex", StringComparison.Ordinal));
        Assert.Contains(console.StatusMessages, m => m.StartsWith("Claude Code", StringComparison.Ordinal) && m.Contains("Active", StringComparison.Ordinal));
    }

    [Fact]
    public void ConfigurePutsActiveAndArgs()
    {
        var system = TestData.System("Claude Code");
        var api = new FakeApi()
            .On("GET", "/api/agent-systems", new[] { system })
            .On("PUT", $"/api/agent-systems/{system.Id}", new { ok = true });
        var console = new FakeConsoleInteraction([], [AgentSystemsScreen.View, "Configure", "No", "Back"]);
        console.EnqueueNavigation(NavigationIntent.Open, system.Id.ToString());
        console.EnqueueFieldEdit(new Dictionary<string, string>
        {
            ["name"] = "Claude Code",
            ["executable"] = "/opt/claude",
            ["arguments"] = "-p --yolo",
            ["interactiveArguments"] = "--dangerously-skip-permissions",
            ["modelArg"] = "--model",
            ["thinkingLevelArg"] = "--effort",
        });

        new AgentSystemsScreen(CliSessions.Create(api, console)).Run();

        var body = JsonNode.Parse(api.Sent("PUT", $"/api/agent-systems/{system.Id}").Single().Body!)!;
        Assert.Equal("/opt/claude", body["executable"]!.GetValue<string>());
        Assert.Equal("-p --yolo", body["arguments"]!.GetValue<string>());
        Assert.Equal("--dangerously-skip-permissions", body["interactiveArguments"]!.GetValue<string>());
        Assert.Equal("--effort", body["thinkingLevelArg"]!.GetValue<string>());
        Assert.False(body["active"]!.GetValue<bool>());
        var fields = console.FieldEditFields.Single();
        Assert.Equal("claude code", fields.Single(f => f.Key == "executable").InitialValue);
        Assert.Equal("--interactive", fields.Single(f => f.Key == "interactiveArguments").InitialValue);
    }

    [Fact]
    public void AddModelAndLevel()
    {
        var system = TestData.System("Claude Code");
        var api = new FakeApi()
            .On("GET", "/api/agent-systems", new[] { system })
            .On("POST", $"/api/agent-systems/{system.Id}/models", new { id = Guid.NewGuid() })
            .On("POST", $"/api/agent-systems/{system.Id}/levels", new { id = Guid.NewGuid() });
        var console = new FakeConsoleInteraction([], [AgentSystemsScreen.View, "Add model", "Add thinking level", "Back"]);
        console.EnqueueNavigation(NavigationIntent.Open, system.Id.ToString());
        console.EnqueueFieldEdit(new Dictionary<string, string> { ["value"] = "claude-opus-5-5", ["name"] = "Opus 5.5" });
        console.EnqueueNavigation(NavigationIntent.Open, system.Id.ToString());
        console.EnqueueFieldEdit(new Dictionary<string, string> { ["value"] = "max", ["name"] = "" });

        new AgentSystemsScreen(CliSessions.Create(api, console)).Run();

        var model = JsonNode.Parse(api.Sent("POST", $"/api/agent-systems/{system.Id}/models").Single().Body!)!;
        Assert.Equal("claude-opus-5-5", model["value"]!.GetValue<string>());
        Assert.Equal("Opus 5.5", model["name"]!.GetValue<string>());
        var level = JsonNode.Parse(api.Sent("POST", $"/api/agent-systems/{system.Id}/levels").Single().Body!)!;
        Assert.Equal("max", level["value"]!.GetValue<string>());
        Assert.Null(level["name"]);
    }
}

/// <summary>TEST-039 integration: what the CLI's configure sends is what the API then returns.</summary>
[Collection("Service")]
public sealed class AgentSystemsConfigureIntegrationTests(ServiceFactory factory) : IClassFixture<ServiceFactory>
{
    [Fact]
    public async Task CliPutEqualsApiGet()
    {
        using var harness = new CliIntegrationHarness(factory);
        var id = factory.WithDb(db =>
        {
            var system = new AgentSystem { Name = "Cli Put " + Guid.NewGuid().ToString("N")[..6], Executable = "tool", Arguments = "-p", ModelArg = "--model" };
            system.Models.Add(new AgentSystemModel { Name = "m", Value = "m" });
            db.AgentSystems.Add(system);
            db.SaveChanges();
            return system.Id;
        });
        var console = new FakeConsoleInteraction([], [AgentSystemsScreen.View, "Configure", "No", "Back"]);
        console.EnqueueNavigation(NavigationIntent.Open, id.ToString());
        console.EnqueueFieldEdit(new Dictionary<string, string>
        {
            ["name"] = "Cli Put Renamed " + id.ToString("N")[..6],
            ["executable"] = "/usr/local/bin/tool",
            ["arguments"] = "-p --all",
            ["interactiveArguments"] = "--chat",
            ["modelArg"] = "-m",
            ["thinkingLevelArg"] = "-t",
        });

        new AgentSystemsScreen(harness.Session(console)).Run();

        var systems = await factory.Authorized().GetFromJsonAsync<JsonArray>("/api/agent-systems");
        var saved = systems!.Single(s => s!["id"]!.GetValue<Guid>() == id)!;
        Assert.Equal("Cli Put Renamed " + id.ToString("N")[..6], saved["name"]!.GetValue<string>());
        Assert.Equal("/usr/local/bin/tool", saved["executable"]!.GetValue<string>());
        Assert.Equal("-p --all", saved["arguments"]!.GetValue<string>());
        Assert.Equal("--chat", saved["interactiveArguments"]!.GetValue<string>());
        Assert.Equal("-m", saved["modelArg"]!.GetValue<string>());
        Assert.Equal("-t", saved["thinkingLevelArg"]!.GetValue<string>());
        Assert.False(saved["active"]!.GetValue<bool>());
    }
}
