using System.Net;
using System.Text.Json.Nodes;
using DevCraft.Core.Mcp;

namespace DevCraft.Core.Tests.McpResponses;

/// <summary>An MCP server over a fixed HTTP answer, with a token file and a captured diagnostics stream.</summary>
public sealed class McpHarness : IDisposable
{
    public const string Token = "mcp-harness-token-0123456789abcdef";

    private readonly TestDirectory _directory = new();

    public McpHarness(string body, HttpStatusCode status = HttpStatusCode.OK, string[]? args = null)
    {
        File.WriteAllText(_directory.File("api-token"), Token + "\n");
        Handler = new FixedResponseHandler(body, status);
        var options = McpServerOptions.From(
            ["--api", "http://127.0.0.1:5517", "--token-file", _directory.File("api-token"), "--profile", _directory.Path, .. args ?? []],
            () => new Configuration.AppConfig());
        Options = options;
        Server = new DevCraftMcpServer(options, Handler, Diagnostics);
    }

    public FixedResponseHandler Handler { get; }

    public McpServerOptions Options { get; }

    public DevCraftMcpServer Server { get; }

    public StringWriter Diagnostics { get; } = new();

    public async Task<JsonObject> Request(string path)
    {
        var message = new JsonObject
        {
            ["jsonrpc"] = "2.0",
            ["id"] = 1,
            ["method"] = "tools/call",
            ["params"] = new JsonObject { ["name"] = DevCraftMcpServer.RequestTool, ["arguments"] = new JsonObject { ["path"] = path } },
        };
        return JsonNode.Parse((await Server.HandleAsync(message.ToJsonString()))!)!["result"]!.AsObject();
    }

    public async Task<JsonObject> Send(string method)
    {
        var message = new JsonObject { ["jsonrpc"] = "2.0", ["id"] = 1, ["method"] = method };
        return JsonNode.Parse((await Server.HandleAsync(message.ToJsonString()))!)!["result"]!.AsObject();
    }

    public static string Text(JsonObject result) => result["content"]![0]!["text"]!.GetValue<string>();

    public static bool IsError(JsonObject result) => result["isError"]!.GetValue<bool>();

    /// <summary>A body whose tool text ("HTTP 200 OK\n\n" + body) is exactly <paramref name="toolTextBytes"/> ASCII bytes.</summary>
    public static string BodyForToolText(int toolTextBytes) => new('a', toolTextBytes - "HTTP 200 OK\n\n".Length);

    public void Dispose() => _directory.Dispose();
}
