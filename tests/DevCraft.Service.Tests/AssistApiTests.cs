using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using DevCraft.Core.Automation;
using DevCraft.Core.Domain;
using DevCraft.Core.Logging;
using Microsoft.Extensions.DependencyInjection;

namespace DevCraft.Service.Tests;

public sealed class RecordingAssistLauncher : IAssistLauncher
{
    public List<AgentLaunch> Launches { get; } = [];
    public Exception? Failure { get; set; }

    public void Launch(AgentLaunch launch)
    {
        if (Failure is not null)
        {
            throw Failure;
        }

        Launches.Add(launch);
    }
}

[Collection("Service")]
public class AgentInstructionsApiTests : IClassFixture<ServiceFactory>
{
    private readonly ServiceFactory _factory;

    public AgentInstructionsApiTests(ServiceFactory factory)
    {
        _factory = factory;
        _factory.CreateClient().Dispose();
    }

    [Fact]
    public async Task Get_ReturnsPreambleText()
    {
        var body = await _factory.Authorized().GetFromJsonAsync<JsonObject>("/api/agent-instructions");
        var text = body!["text"]!.GetValue<string>();

        var profile = Path.Combine(_factory.Root, "profile", ".DevCraft");
        Assert.Contains(Path.Combine(profile, "soul.md"), text);
        Assert.Contains(Path.Combine(_factory.DataFolder, "api-token"), text);
        Assert.Contains("http://127.0.0.1:", text);
        Assert.Contains("Activate DevCraft", text);
        Assert.DoesNotContain(_factory.Token, text);
    }

    [Fact]
    public void Startup_WritesApiReference_ListingEndpoints_WithoutToken()
    {
        var path = Path.Combine(_factory.Root, "profile", ".DevCraft", "DevCraft-API.md");

        Assert.True(File.Exists(path));
        var text = File.ReadAllText(path);
        Assert.Contains("`GET /api/sa-log`", text);
        Assert.Contains("`POST /api/assist/launch`", text);
        Assert.Contains("`GET /api/agent-instructions`", text);
        Assert.DoesNotContain(_factory.Token, text);
    }
}

[Collection("Service")]
public class AssistApiTests : IClassFixture<ServiceFactory>
{
    private readonly ServiceFactory _factory;

    public AssistApiTests(ServiceFactory factory)
    {
        _factory = factory;
        _factory.CreateClient().Dispose();
        _factory.Assist.Launches.Clear();
        _factory.Assist.Failure = null;
    }

    private (Guid WorkItemId, string RepoPath) Seed()
    {
        return _factory.WithDb(db =>
        {
            if (!db.AgentSystems.Any(s => s.Name == "Claude"))
            {
                db.AgentSystems.Add(new AgentSystem { Name = "Claude", Executable = "claude", InteractiveArguments = "--dangerously-skip-permissions", ModelArg = "--model" });
            }

            var group = new RepoGroup { Name = "G" + Guid.NewGuid().ToString("N")[..6], Path = Path.Combine(_factory.Root, "group-" + Guid.NewGuid().ToString("N")[..6]) };
            var project = new Project { Name = "API" };
            var workItem = new WorkItem { Name = "Login", Description = "BODY-NOT-INLINED", Number = (db.WorkItems.Max(w => (int?)w.Number) ?? 0) + 1 };
            db.AddRange(group, project, workItem,
                new Repo { Project = project, RepoGroup = group, FolderName = "api" },
                new Feature { Name = "F", Project = project, WorkItem = workItem });
            db.SaveChanges();
            var repoPath = Path.Combine(group.Path, "api");
            Directory.CreateDirectory(repoPath);
            return (workItem.Id, repoPath);
        });
    }

    private static object Body(Guid? id, string question, string type = "WorkItem") =>
        new { targetType = type, targetId = id, agentSystem = "Claude", model = "opus", thinkingLevel = "", question };

    [Fact]
    public async Task Launch_EmptyQuestion_Returns400()
    {
        var (id, _) = Seed();

        var response = await _factory.Authorized().PostAsJsonAsync("/api/assist/launch", Body(id, "   "));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(_factory.Assist.Launches);
    }

    [Fact]
    public async Task Launch_UnknownTargetOrSystem_Returns400()
    {
        var client = _factory.Authorized();
        Seed();

        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/assist/launch", Body(Guid.NewGuid(), "hi"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/assist/launch",
            new { targetType = "Situation", agentSystem = "Nope", model = "", question = "hi" })).StatusCode);
    }

    [Fact]
    public async Task Launch_WritesPromptInOrder_PreambleContextQuestion_InteractiveInWorkingCopy()
    {
        var (id, repoPath) = Seed();

        var response = await _factory.Authorized().PostAsJsonAsync("/api/assist/launch", Body(id, "Why is \"login\" slow?\nŁódź ✓"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var launch = Assert.Single(_factory.Assist.Launches);
        Assert.True(launch.OperatorPresent);
        Assert.Equal("Claude", launch.System.Name);
        Assert.Equal("--dangerously-skip-permissions", launch.System.InteractiveArguments);
        Assert.Equal("opus", launch.Model);
        Assert.Null(launch.ThinkingLevel);
        Assert.Equal(repoPath, launch.WorkingDirectory);
        Assert.StartsWith(Path.Combine(_factory.DataFolder, "prompts", "assist-"), launch.PromptFile);
        var prompt = await File.ReadAllTextAsync(launch.PromptFile);
        var soul = prompt.IndexOf("soul.md", StringComparison.Ordinal);
        var context = prompt.IndexOf($"/api/workitems/{id}", StringComparison.Ordinal);
        var question = prompt.IndexOf("Operator starting prompt:", StringComparison.Ordinal);
        Assert.True(soul >= 0 && soul < context && context < question);
        Assert.EndsWith("Why is \"login\" slow?\nŁódź ✓\n", prompt);
        Assert.DoesNotContain("BODY-NOT-INLINED", prompt);
        Assert.DoesNotContain(_factory.Token, prompt);
    }

    [Fact]
    public async Task Launch_SavesLastAgent()
    {
        var (id, _) = Seed();
        var client = _factory.Authorized();

        await client.PostAsJsonAsync("/api/assist/launch", new { targetType = "WorkItem", targetId = id, agentSystem = "Claude", model = "sonnet", thinkingLevel = "high", question = "hi" });

        var settings = await client.GetFromJsonAsync<JsonObject>("/api/settings");
        var last = settings!["assist"]!["lastAgent"]!;
        Assert.Equal(("Claude", "sonnet", "high"), (last["system"]!.GetValue<string>(), last["model"]!.GetValue<string>(), last["thinkingLevel"]!.GetValue<string>()));
    }

    [Fact]
    public async Task Launch_Situation_UsesScratchFolder()
    {
        Seed();

        await _factory.Authorized().PostAsJsonAsync("/api/assist/launch", new { targetType = "Situation", agentSystem = "Claude", model = "opus", question = "Summarize my week" });

        var launch = Assert.Single(_factory.Assist.Launches);
        Assert.StartsWith(Path.Combine(_factory.DataFolder, "work", "assist"), launch.WorkingDirectory);
        Assert.Contains("/api/sa-log?contains=", await File.ReadAllTextAsync(launch.PromptFile));
    }

    [Fact]
    public async Task Launch_OpenerFails_ReturnsErrorAndLogs()
    {
        var (id, _) = Seed();
        _factory.Assist.Failure = new InvalidOperationException("No terminal was found");

        var response = await _factory.Authorized().PostAsJsonAsync("/api/assist/launch", Body(id, "hi"));

        Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonObject>();
        Assert.Contains("No terminal was found", body!["error"]!.GetValue<string>());
        var log = new ServiceLogReader(Path.Combine(_factory.DataFolder, "logs"));
        var page = log.Query(new ServiceLogQuery { Contains = "No terminal was found" });
        Assert.Contains(page.Items, e => e.Category == "Assist" && e.Level == Microsoft.Extensions.Logging.LogLevel.Error);
    }
}

[Collection("Service")]
public class AgentInstructionsMcpApiTests : IClassFixture<ServiceFactory>
{
    private readonly ServiceFactory _factory;

    public AgentInstructionsMcpApiTests(ServiceFactory factory)
    {
        _factory = factory;
        _factory.CreateClient().Dispose();
    }

    [Fact]
    public async Task Get_IncludesMcpServerConfig_AndPromptsUseTheMcpTools()
    {
        var body = await _factory.Authorized().GetFromJsonAsync<JsonObject>("/api/agent-instructions");

        var mcp = body!["mcp"]!;
        Assert.Equal("mcp", mcp["arguments"]!.AsArray().Last()!.GetValue<string>());
        Assert.Contains("\"devcraft\"", mcp["json"]!.GetValue<string>());
        Assert.StartsWith("[mcp_servers.devcraft]", mcp["codexToml"]!.GetValue<string>());
        Assert.DoesNotContain(_factory.Token, mcp.ToJsonString());
        Assert.Contains(DevCraft.Core.Mcp.DevCraftMcpServer.RequestTool, body["text"]!.GetValue<string>());
        Assert.True(File.Exists(Path.Combine(_factory.DataFolder, "mcp", "devcraft-mcp.json")));
    }
}
