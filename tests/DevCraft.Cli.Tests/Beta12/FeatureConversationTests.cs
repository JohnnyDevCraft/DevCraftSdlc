using System.Net;
using System.Text.RegularExpressions;
using DevCraft.Cli.Board;
using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Automation;
using DevCraft.Core.Configuration;
using DevCraft.Core.Domain;
using DevCraft.Core.FeatureReads;

namespace DevCraft.Cli.Tests.Beta12;

/// <summary>
/// Beta 12 TASK-028, WI-8 Phase 8: the feature conversation runs in the working copy with the bounded bootstrap as its
/// prompt, and gets the DevCraft MCP server when the service describes one.
/// </summary>
public sealed partial class FeatureConversationTests : IDisposable
{
    private readonly string _copy = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "devcraft-talk-" + Guid.NewGuid().ToString("N"))).FullName;

    public void Dispose() => Directory.Delete(_copy, recursive: true);

    private static FakeApi Api(FeatureCard card, string system = "Claude Code", bool mcp = true)
    {
        var api = new FakeApi()
            .On("GET", FeatureReadRoutes.Bootstrap(card.Id), new { feature = new { name = "Talk feature", marker = "bootstrap-marker-42" } })
            .On("GET", "/api/agent-systems", new[] { TestData.System(system, models: ["opus"]) })
            .On("GET", "/api/settings", new AppConfig());
        return mcp
            ? api.On("GET", "/api/agent-instructions", new { text = "Desktop text", mcp = new { command = "/opt/devcraft/devcraft-service", arguments = new[] { "mcp" }, json = "{\"mcpServers\":{\"devcraft\":{\"command\":\"/opt/devcraft/devcraft-service\",\"args\":[\"mcp\"]}}}", codexToml = "" } })
            : api.On("GET", "/api/agent-instructions", new { error = "down" }, HttpStatusCode.InternalServerError);
    }

    private FeatureCard Card() => BoardTestData.Card("Talk feature", FeatureStatus.Implementation, workingCopy: _copy);

    private static (FakeInteractiveProcessRunner Runner, FeatureToolsForTests Tools) Start(FakeApi api, FeatureCard card, string system = "Claude Code")
    {
        var console = new FakeConsoleInteraction([], [system, "opus", "high"]);
        var tools = FeatureToolsForTests.Create();
        new FeatureConversation(CliSessions.Create(api, console), tools.Tools).Start(card);
        return (tools.Interactive, tools);
    }

    [Fact]
    public void StartReadsTheBootstrapAndNotTheContext()
    {
        var card = Card();
        var api = Api(card);

        var (runner, _) = Start(api, card);

        var run = Assert.Single(runner.Runs);
        Assert.Equal(_copy, run.WorkingDirectory);
        Assert.Single(api.Sent("GET", FeatureReadRoutes.Bootstrap(card.Id)));
        Assert.Empty(api.Sent("GET", $"/api/features/{card.Id}/context"));
    }

    [Fact]
    public void ThePromptCarriesTheBootstrapAndTheReadOrder()
    {
        var card = Card();

        var prompt = Assert.Single(Start(Api(card), card).Runner.Runs).PromptText!;

        Assert.Contains("bootstrap-marker-42", prompt);
        Assert.Contains(FeatureReadOrder.Steps(card.Id, null), prompt);
    }

    [Fact]
    public void ThePromptCarriesApiAccessAndTheUntrustedInputRule()
    {
        var card = Card();

        var prompt = Assert.Single(Start(Api(card), card).Runner.Runs).PromptText!;

        Assert.Contains(Core.Mcp.DevCraftMcpServer.RequestTool, prompt);
        Assert.Contains(FeatureReadOrder.UntrustedInput, prompt);
    }

    [Fact]
    public void TheTokenIsInNeitherThePromptNorThePromptFile()
    {
        var card = Card();
        var api = Api(card, mcp: false);
        var token = File.ReadAllText(api.TokenFile).Trim();
        string? fileText = null;
        var console = new FakeConsoleInteraction([], ["Claude Code", "opus", "high"]);
        var tools = FeatureToolsForTests.Create();
        tools.Interactive.OnRun = _ => fileText = File.ReadAllText(PromptFile().Match(tools.Interactive.Runs[^1].CommandLine).Groups[1].Value);

        new FeatureConversation(CliSessions.Create(api, console), tools.Tools).Start(card);

        Assert.DoesNotContain(token, Assert.Single(tools.Interactive.Runs).PromptText!);
        Assert.NotNull(fileText);
        Assert.DoesNotContain(token, fileText);
    }

    [Fact]
    public void ABootstrapFailureLaunchesNothingAndReportsTheError()
    {
        var card = Card();
        var api = Api(card).On("GET", FeatureReadRoutes.Bootstrap(card.Id), new { error = "not_found", detail = "No such Feature." }, HttpStatusCode.NotFound);
        var console = new FakeConsoleInteraction([], ["Claude Code", "opus", "high"]);
        var tools = FeatureToolsForTests.Create();

        new FeatureConversation(CliSessions.Create(api, console), tools.Tools).Start(card);

        Assert.Empty(tools.Interactive.Runs);
        Assert.Empty(api.Sent("GET", $"/api/features/{card.Id}/context"));
        Assert.NotEmpty(console.StatusMessages);
    }

    [Fact]
    public void WithMcpInstructionsTheAgentGetsTheDevCraftMcpServer()
    {
        var card = Card();
        var api = Api(card, system: "Claude");
        var token = File.ReadAllText(api.TokenFile).Trim();
        string? config = null;
        string? configPath = null;
        var console = new FakeConsoleInteraction([], ["Claude", "opus", "high"]);
        var tools = FeatureToolsForTests.Create();
        tools.Interactive.OnRun = _ =>
        {
            configPath = McpConfig().Match(tools.Interactive.Runs[^1].CommandLine).Groups[1].Value;
            config = File.ReadAllText(configPath);
        };

        new FeatureConversation(CliSessions.Create(api, console), tools.Tools).Start(card);

        var run = Assert.Single(tools.Interactive.Runs);
        Assert.Contains("--mcp-config", run.CommandLine);
        Assert.Contains("\"mcpServers\"", config);
        Assert.Equal(Path.GetDirectoryName(tools.Interactive.PromptFiles.Single()), Path.GetDirectoryName(configPath));
        Assert.False(File.Exists(configPath));
        Assert.DoesNotContain(token, run.CommandLine);
        Assert.DoesNotContain(token, config);
        Assert.DoesNotContain(token, run.PromptText!);
    }

    [Fact]
    public void WithoutMcpInstructionsThePromptCarriesTheCurlFallbackAndStillLaunches()
    {
        var card = Card();
        var api = Api(card, system: "Claude", mcp: false);

        var (runner, _) = Start(api, card, "Claude");

        var run = Assert.Single(runner.Runs);
        Assert.DoesNotContain("--mcp-config", run.CommandLine);
        Assert.Contains($"TOKEN=$(cat '{api.TokenFile}')", run.PromptText);
    }

    [Fact]
    public void OpenWorkingCopyReplacesOpenFeatureDirectory()
    {
        var card = BoardTestData.Card("Open me", FeatureStatus.Implementation, workingCopy: _copy);
        var console = new FakeConsoleInteraction([], [CardMenu.OpenWorkingCopy]);
        var tools = FeatureToolsForTests.Create();

        new CardMenu(CliSessions.Create(new FakeApi(), console), tools.Tools).Run(card);

        Assert.Contains(CardMenu.OpenWorkingCopy, console.SelectChoices[0]);
        Assert.DoesNotContain(console.SelectChoices[0], c => c.Contains("Feature Directory", StringComparison.Ordinal));
        Assert.Equal([_copy], tools.Opener.Opened);
    }

    [GeneratedRegex(@"Read the file (\S+\.md) ")]
    private static partial Regex PromptFile();

    [GeneratedRegex(@"--mcp-config '?([^' ]+)'?")]
    private static partial Regex McpConfig();
}
