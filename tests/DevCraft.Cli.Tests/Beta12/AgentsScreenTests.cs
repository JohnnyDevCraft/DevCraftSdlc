using System.Net;
using System.Text.Json.Nodes;
using DevCraft.Cli.Agents;
using DevCraft.Cli.Navigation;
using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Domain;

namespace DevCraft.Cli.Tests.Beta12;

/// <summary>TEST-038: step agents and review agents from the CLI, with the UI's fields and rules (TASK-058, TASK-059).</summary>
public sealed class AgentsScreenTests
{
    private static readonly Guid ProjectId = Guid.NewGuid();
    private static readonly Guid SkillOne = Guid.NewGuid();
    private static readonly Guid SkillTwo = Guid.NewGuid();
    private static readonly Guid GovernanceOne = Guid.NewGuid();

    private static (FakeApi Api, AgentSystem System) Service()
    {
        var system = TestData.System("Claude Code");
        var api = new FakeApi()
            .On("GET", "/api/agent-systems", new[] { system })
            .On("GET", "/api/projects", new[] { new { id = ProjectId, name = "Shop", remoteRepoUrl = "https://example.test/shop" } })
            .On("GET", "/api/library/skills", new[] { new { id = SkillOne, name = "Review", content = "r" }, new { id = SkillTwo, name = "Plan", content = "p" } })
            .On("GET", "/api/library/governance", new[] { new { id = GovernanceOne, name = "Security", content = "s" } })
            .On("GET", "/api/agents", Array.Empty<object>())
            .On("GET", "/api/review-agents", Array.Empty<object>())
            .On("POST", "/api/agents", new { id = Guid.NewGuid() })
            .On("POST", "/api/review-agents", new { id = Guid.NewGuid() })
            .On("PUT", "/api/agents/*", new { id = Guid.NewGuid() })
            .On("DELETE", "/api/agents/*", new { ok = true });
        return (api, system);
    }

    private static object Entry(Guid id, AgentSystem system, string name = "Planner") => new
    {
        agent = new
        {
            id, name, systemId = system.Id, system = system.Name, modelId = system.Models[0].Id, model = system.Models[0].Name,
            thinkingLevelId = (Guid?)null, thinkingLevel = (string?)null, personaPrompt = "Old prompt", projectId = (Guid?)null, project = (string?)null,
            status = "Discovery", gated = false, active = (bool?)null,
        },
        links = new { skillIds = new[] { SkillOne }, governanceIds = Array.Empty<Guid>() },
    };

    [Fact]
    public void AgentCrudAllFields()
    {
        var id = Guid.NewGuid();
        var (api, system) = Service();
        api.On("GET", "/api/agents", new[] { Entry(id, system) });
        var console = new FakeConsoleInteraction([], [
            // create
            "Claude Code", "opus", "high", "Shop", "Planning", "Yes",
            // edit: action, system, model, level, project, status, gated, keep skills
            "Edit", "Claude Code", "sonnet", "(default)", "(all projects)", "Research", "No", "Keep",
            // delete
            "Delete", "Yes",
        ]);
        console.EnqueueNavigation(NavigationIntent.New);
        console.EnqueueFieldEdit(new Dictionary<string, string> { ["name"] = "Planner" });
        console.EnqueueTextEdit("Plan carefully.");
        console.EnqueueSelectMany("Review", "Plan");
        console.EnqueueSelectMany("Security");
        console.EnqueueNavigation(NavigationIntent.Open, id.ToString());
        console.EnqueueFieldEdit(new Dictionary<string, string> { ["name"] = "Planner 2" });
        console.EnqueueTextEdit("New prompt.");
        console.EnqueueSelectMany();
        console.EnqueueNavigation(NavigationIntent.Open, id.ToString());

        new AgentListScreen(CliSessions.Create(api, console), AgentListKind.Step).Run();

        var created = JsonNode.Parse(api.Sent("POST", "/api/agents").Single().Body!)!;
        Assert.Equal("Planner", created["name"]!.GetValue<string>());
        Assert.Equal(system.Id, created["systemId"]!.GetValue<Guid>());
        Assert.Equal(system.Models.Single(m => m.Value == "opus").Id, created["modelId"]!.GetValue<Guid>());
        Assert.Equal(system.ThinkingLevels.Single(t => t.Value == "high").Id, created["thinkingLevelId"]!.GetValue<Guid>());
        Assert.Equal(ProjectId, created["projectId"]!.GetValue<Guid>());
        Assert.Equal("Plan carefully.", created["personaPrompt"]!.GetValue<string>());
        Assert.Equal("Planning", created["status"]!.GetValue<string>());
        Assert.True(created["gated"]!.GetValue<bool>());
        Assert.Equal([SkillOne, SkillTwo], created["skillIds"]!.AsArray().Select(n => n!.GetValue<Guid>()).ToArray());
        Assert.Equal([GovernanceOne], created["governanceIds"]!.AsArray().Select(n => n!.GetValue<Guid>()).ToArray());

        var edited = JsonNode.Parse(api.Sent("PUT", $"/api/agents/{id}").Single().Body!)!;
        Assert.Equal("Planner 2", edited["name"]!.GetValue<string>());
        Assert.Equal(system.Models.Single(m => m.Value == "sonnet").Id, edited["modelId"]!.GetValue<Guid>());
        Assert.Null(edited["thinkingLevelId"]);
        Assert.Null(edited["projectId"]);
        Assert.Equal("Research", edited["status"]!.GetValue<string>());
        Assert.False(edited["gated"]!.GetValue<bool>());
        Assert.Equal("New prompt.", edited["personaPrompt"]!.GetValue<string>());
        Assert.Equal([SkillOne], edited["skillIds"]!.AsArray().Select(n => n!.GetValue<Guid>()).ToArray());
        Assert.Contains("Old prompt", console.TextEditInitialTexts);
        Assert.Contains(console.FieldEditFields, fields => fields.Any(f => f.Key == "name" && f.InitialValue == "Planner"));

        Assert.Single(api.Sent("DELETE", $"/api/agents/{id}"));
    }

    [Fact]
    public void ReviewAgentSendsNullStatusFalseGated()
    {
        var (api, _) = Service();
        var console = new FakeConsoleInteraction([], ["Claude Code", "sonnet", "(default)", "(all projects)", "No"]);
        console.EnqueueNavigation(NavigationIntent.New);
        console.EnqueueFieldEdit(new Dictionary<string, string> { ["name"] = "Reviewer" });

        new AgentListScreen(CliSessions.Create(api, console), AgentListKind.Review).Run();

        var body = JsonNode.Parse(api.Sent("POST", "/api/review-agents").Single().Body!)!;
        Assert.Null(body["status"]);
        Assert.False(body["gated"]!.GetValue<bool>());
        Assert.False(body["active"]!.GetValue<bool>());
        Assert.Contains("Active", console.SelectTitles);
        Assert.DoesNotContain("Status", console.SelectTitles);
    }

    [Fact]
    public void StepAgentSendsNullActive()
    {
        var (api, _) = Service();
        var console = new FakeConsoleInteraction([], ["Claude Code", "sonnet", "(default)", "(all projects)", "Discovery", "No"]);
        console.EnqueueNavigation(NavigationIntent.New);
        console.EnqueueFieldEdit(new Dictionary<string, string> { ["name"] = "Planner" });

        new AgentListScreen(CliSessions.Create(api, console), AgentListKind.Step).Run();

        var body = JsonNode.Parse(api.Sent("POST", "/api/agents").Single().Body!)!;
        Assert.Null(body["active"]);
        Assert.Equal("Discovery", body["status"]!.GetValue<string>());
        Assert.DoesNotContain("Active", console.SelectTitles);
    }

    /// <summary>TEST-503 (WI-145 R32): Build &amp; Test is a role of its own, with no step and no gate.</summary>
    [Fact]
    public void ABuildTestAgentSendsItsRoleAndNoGate()
    {
        var (api, _) = Service();
        var console = new FakeConsoleInteraction([], ["Claude Code", "sonnet", "(default)", "(all projects)", AgentListScreen.BuildTest]);
        console.EnqueueNavigation(NavigationIntent.New);
        console.EnqueueFieldEdit(new Dictionary<string, string> { ["name"] = "Builder" });

        new AgentListScreen(CliSessions.Create(api, console), AgentListKind.Step).Run();

        var body = JsonNode.Parse(api.Sent("POST", "/api/agents").Single().Body!)!;
        Assert.Equal("BuildTest", body["role"]!.GetValue<string>());
        Assert.False(body["gated"]!.GetValue<bool>());
        Assert.DoesNotContain(AgentListScreen.GatedTitle, console.SelectTitles);
    }

    [Fact]
    public void DeleteInUseShowsRefusal()
    {
        var id = Guid.NewGuid();
        var (api, system) = Service();
        api.On("GET", "/api/agents", new[] { Entry(id, system) })
            .On("DELETE", $"/api/agents/{id}", new { error = "This Agent is in use and cannot be deleted." }, HttpStatusCode.Conflict);
        var console = new FakeConsoleInteraction([], ["Delete", "Yes"]);
        console.EnqueueNavigation(NavigationIntent.Open, id.ToString());

        new AgentListScreen(CliSessions.Create(api, console), AgentListKind.Step).Run();

        Assert.Contains("This Agent is in use and cannot be deleted.", console.StatusMessages);
        Assert.Contains("Delete Planner?", console.SelectTitles);
    }

    [Fact]
    public void MenuOffersAgentsReviewAgentsAndAgentSystems()
    {
        var (api, _) = Service();
        var console = new FakeConsoleInteraction([], ["Back"]);

        new AgentsMenu().Run(CliSessions.Create(api, console));

        Assert.Equal(["Agents", "Review Agents", "Agent Systems", "Back"], console.SelectChoices[0].ToArray());
    }
}
