using System.Net;
using System.Text.Json.Nodes;
using DevCraft.Core.Automation;
using DevCraft.Core.Domain;
using DevCraft.Core.Mcp;

namespace DevCraft.Core.Tests;

public class DevCraftMcpServerTests
{
    private const string Token = "tok-1234567890abcdef1234567890abcdef";

    private sealed class RecordingHandler(HttpStatusCode status = HttpStatusCode.OK, string body = """{"ok":true}""") : HttpMessageHandler
    {
        public List<(HttpMethod Method, Uri Uri, string? Authorization, string? Body)> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var content = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            Requests.Add((request.Method, request.RequestUri!, request.Headers.Authorization?.ToString(), content));
            return new HttpResponseMessage(status) { Content = new StringContent(body) };
        }
    }

    private static (DevCraftMcpServer Server, RecordingHandler Handler, TestDirectory Directory) Create(HttpStatusCode status = HttpStatusCode.OK, string body = """{"ok":true}""")
    {
        var directory = new TestDirectory();
        File.WriteAllText(directory.File("api-token"), Token + "\n");
        var handler = new RecordingHandler(status, body);
        var server = new DevCraftMcpServer(new McpServerOptions("http://127.0.0.1:5517", directory.File("api-token"), directory.Path), handler);
        return (server, handler, directory);
    }

    private static async Task<JsonObject> Send(DevCraftMcpServer server, object id, string method, JsonObject? parameters = null)
    {
        var message = new JsonObject { ["jsonrpc"] = "2.0", ["id"] = JsonValue.Create(id), ["method"] = method };
        if (parameters is not null)
        {
            message["params"] = parameters;
        }

        var response = await server.HandleAsync(message.ToJsonString());
        return JsonNode.Parse(response!)!.AsObject();
    }

    private static Task<JsonObject> Call(DevCraftMcpServer server, string tool, JsonObject arguments) =>
        Send(server, 7, "tools/call", new JsonObject { ["name"] = tool, ["arguments"] = arguments });

    private static string Text(JsonObject response) => response["result"]!["content"]![0]!["text"]!.GetValue<string>();

    private static bool IsError(JsonObject response) => response["result"]!["isError"]!.GetValue<bool>();

    [Fact]
    public async Task Initialize_NegotiatesVersion_AndAdvertisesTools()
    {
        var (server, _, directory) = Create();
        using var _ = directory;

        var known = await Send(server, 1, "initialize", new JsonObject { ["protocolVersion"] = "2025-03-26" });
        var unknown = await Send(server, "a", "initialize", new JsonObject { ["protocolVersion"] = "1999-01-01" });

        Assert.Equal("2025-03-26", known["result"]!["protocolVersion"]!.GetValue<string>());
        Assert.Equal("2025-06-18", unknown["result"]!["protocolVersion"]!.GetValue<string>());
        Assert.Equal("a", unknown["id"]!.GetValue<string>());
        Assert.NotNull(known["result"]!["capabilities"]!["tools"]);
        Assert.Equal("devcraft", known["result"]!["serverInfo"]!["name"]!.GetValue<string>());
    }

    [Fact]
    public async Task ToolsList_HasRequestAndReference()
    {
        var (server, _, directory) = Create();
        using var _ = directory;

        var tools = (await Send(server, 2, "tools/list"))["result"]!["tools"]!.AsArray().Select(t => t!["name"]!.GetValue<string>());

        Assert.Equal([DevCraftMcpServer.RequestTool, DevCraftMcpServer.ReferenceTool], tools);
    }

    [Fact]
    public async Task Notifications_GetNoResponse_UnknownMethods_AndBadJson_GetErrors()
    {
        var (server, _, directory) = Create();
        using var _ = directory;

        Assert.Null(await server.HandleAsync("""{"jsonrpc":"2.0","method":"notifications/initialized"}"""));
        Assert.Equal(-32601, (await Send(server, 3, "resources/list"))["error"]!["code"]!.GetValue<int>());
        Assert.Contains("-32700", await server.HandleAsync("{not json"));
    }

    [Fact]
    public async Task Request_SendsBearerFromTokenFile_AndReturnsStatusAndBody()
    {
        var (server, handler, directory) = Create(body: """{"id":"w1"}""");
        using var _ = directory;

        var get = await Call(server, DevCraftMcpServer.RequestTool, new JsonObject { ["path"] = "/api/workitems?contains=login" });
        var post = await Call(server, DevCraftMcpServer.RequestTool, new JsonObject
        {
            ["method"] = "post",
            ["path"] = "http://127.0.0.1:5517/api/runs/r1/fail",
            ["body"] = new JsonObject { ["reason"] = "x", ["authRequired"] = true },
        });

        Assert.False(IsError(get));
        Assert.StartsWith("HTTP 200 OK", Text(get));
        Assert.Contains("""{"id":"w1"}""", Text(get));
        Assert.Equal(HttpMethod.Get, handler.Requests[0].Method);
        Assert.Equal("http://127.0.0.1:5517/api/workitems?contains=login", handler.Requests[0].Uri.ToString());
        Assert.Equal($"Bearer {Token}", handler.Requests[0].Authorization);
        Assert.Null(handler.Requests[0].Body);
        Assert.Equal(HttpMethod.Post, handler.Requests[1].Method);
        Assert.Equal("/api/runs/r1/fail", handler.Requests[1].Uri.AbsolutePath);
        Assert.Equal("""{"reason":"x","authRequired":true}""", handler.Requests[1].Body);
        Assert.False(IsError(post));
    }

    [Fact]
    public async Task Request_ErrorStatus_IsToolError_AndTokenIsNeverEchoed()
    {
        var (server, _, directory) = Create(HttpStatusCode.NotFound, $$"""{"error":"no such run","echo":"{{Token}}"}""");
        using var _ = directory;

        var response = await Call(server, DevCraftMcpServer.RequestTool, new JsonObject { ["path"] = "/api/runs/nope" });

        Assert.True(IsError(response));
        Assert.StartsWith("HTTP 404", Text(response));
        Assert.DoesNotContain(Token, Text(response));
    }

    [Theory]
    [InlineData("https://evil.example/api/workitems")]
    [InlineData("http://127.0.0.1:9999/api/workitems")]
    [InlineData("/files/x.png")]
    [InlineData("/api/../files/x")]
    [InlineData("//evil.example/api/x")]
    [InlineData("")]
    public async Task Request_OutsideTheApi_IsRefused_WithoutACall(string path)
    {
        var (server, handler, directory) = Create();
        using var _ = directory;

        var response = await Call(server, DevCraftMcpServer.RequestTool, new JsonObject { ["path"] = path });

        Assert.True(IsError(response));
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task Request_MissingTokenFile_IsToolError()
    {
        var (server, handler, directory) = Create();
        using var _ = directory;
        File.Delete(directory.File("api-token"));

        var response = await Call(server, DevCraftMcpServer.RequestTool, new JsonObject { ["path"] = "/api/workitems" });

        Assert.True(IsError(response));
        Assert.Contains("token file", Text(response));
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task Reference_ReturnsTheApiReferenceFile()
    {
        var (server, _, directory) = Create();
        using var _ = directory;

        var missing = await Call(server, DevCraftMcpServer.ReferenceTool, []);
        File.WriteAllText(Path.Combine(directory.Path, ApiReferenceWriter.FileName), "# DevCraft local API reference");
        var present = await Call(server, DevCraftMcpServer.ReferenceTool, []);

        Assert.True(IsError(missing));
        Assert.False(IsError(present));
        Assert.Equal("# DevCraft local API reference", Text(present));
    }

    [Fact]
    public async Task RunAsync_AnswersEachRequestLine()
    {
        var (server, _, directory) = Create();
        using var _ = directory;
        var input = new StringReader("""
            {"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18"}}
            {"jsonrpc":"2.0","method":"notifications/initialized"}

            {"jsonrpc":"2.0","id":2,"method":"ping"}
            """);
        var output = new StringWriter();

        await server.RunAsync(input, output);

        var lines = output.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(2, lines.Length);
        Assert.Contains("\"id\":2", lines[1]);
    }

    [Fact]
    public void Options_ArgumentsOverrideConfig()
    {
        var options = McpServerOptions.From(["--api", "http://127.0.0.1:6000", "--token-file", "/t", "--profile", "/p"], () => throw new IOException("no config"));

        Assert.Equal(new McpServerOptions("http://127.0.0.1:6000", "/t", "/p"), options);
        Assert.StartsWith("http://127.0.0.1:", McpServerOptions.From([], () => throw new IOException("no config")).ApiBaseUrl);
    }
}

public class McpLaunchTests
{
    private static readonly OperatorShell Shell = new("/bin/sh", windows: false);

    private static AgentSystem System(string executable, string arguments = "-p --dangerously-skip-permissions", string interactive = "--dangerously-skip-permissions") =>
        new() { Name = executable, Executable = executable, Arguments = arguments, InteractiveArguments = interactive, ModelArg = "--model" };

    [Fact]
    public void Write_CreatesClaudeConfigFile_WithTheServer()
    {
        using var directory = new TestDirectory();

        var launch = McpLaunch.Write(directory.Path, "/opt/devcraft/devcraft-service", ["mcp"]);

        var json = JsonNode.Parse(File.ReadAllText(launch.ClaudeConfigFile))!;
        Assert.Equal("/opt/devcraft/devcraft-service", json["mcpServers"]!["devcraft"]!["command"]!.GetValue<string>());
        Assert.Equal("mcp", json["mcpServers"]!["devcraft"]!["args"]![0]!.GetValue<string>());
        Assert.StartsWith(directory.Path, launch.ClaudeConfigFile);
    }

    [Fact]
    public void Claude_GetsMcpConfig_RightAfterTheExecutable()
    {
        var launch = new McpLaunch("/opt/devcraft-service", ["mcp"], "/data/mcp/devcraft-mcp.json");

        var headless = AgentCommandBuilder.Build(System("claude"), "opus", null, "/p.md", Shell, windows: false, launch);
        var interactive = AgentCommandBuilder.BuildInteractive(System("claude"), "opus", null, "/p.md", Shell, launch);

        Assert.StartsWith("claude --mcp-config '/data/mcp/devcraft-mcp.json' -p --dangerously-skip-permissions", headless);
        Assert.StartsWith("claude --mcp-config '/data/mcp/devcraft-mcp.json' --dangerously-skip-permissions", interactive);
    }

    [Fact]
    public void Codex_GetsConfigOverrides_BeforeExec()
    {
        var launch = new McpLaunch(@"C:\Users\me\.DevCraft\devcraft-service.exe", ["mcp"], "/unused.json");

        var command = AgentCommandBuilder.Build(System("codex", "exec --dangerously-bypass-approvals-and-sandbox -"), "gpt-5", null, "/p.md", Shell, windows: false, launch);

        Assert.StartsWith("codex -c 'mcp_servers.devcraft.command=\"C:\\\\Users\\\\me\\\\.DevCraft\\\\devcraft-service.exe\"' -c 'mcp_servers.devcraft.args=[\"mcp\"]' -c 'mcp_servers.devcraft.tools.devcraft_request.output_token_limit=60000' exec", command);
    }

    [Fact]
    public void OtherSystems_AndNoLaunch_AreUnchanged()
    {
        var launch = new McpLaunch("/opt/devcraft-service", ["mcp"], "/data/mcp/devcraft-mcp.json");

        Assert.Equal(
            AgentCommandBuilder.Build(System("gemini"), "x", null, "/p.md", Shell, windows: false),
            AgentCommandBuilder.Build(System("gemini"), "x", null, "/p.md", Shell, windows: false, launch));
        Assert.DoesNotContain("--mcp-config", AgentCommandBuilder.Build(System("claude"), "opus", null, "/p.md", Shell, windows: false));
    }

    [Fact]
    public void CodexToml_IsAConfigTable()
    {
        Assert.Equal(
            "[mcp_servers.devcraft]\ncommand = \"/opt/devcraft-service\"\nargs = [\"mcp\"]\n\n[mcp_servers.devcraft.tools.devcraft_request]\noutput_token_limit = 60000\n",
            McpLaunch.CodexToml("/opt/devcraft-service", ["mcp"]));
    }

    [Fact]
    public void Preamble_TellsAgentsToUseTheMcpTools_WithCurlFallback()
    {
        var text = DevCraftAgentPreamble.ApiAccess(new PreambleContext("/home/me/.DevCraft", "http://127.0.0.1:5517", "/data/api-token"));

        Assert.Contains(DevCraftMcpServer.RequestTool, text);
        Assert.Contains(DevCraftMcpServer.ReferenceTool, text);
        Assert.True(text.IndexOf(DevCraftMcpServer.RequestTool, StringComparison.Ordinal) < text.IndexOf("curl", StringComparison.Ordinal));
        Assert.Contains("TOKEN=$(cat '/data/api-token')", text);
    }
}
