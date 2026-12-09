using System.Text.Json.Nodes;
using DevCraft.Core.Mcp;

namespace DevCraft.Service.Tests.Fixtures;

/// <summary>Drives the real MCP server against the in-memory service, the way an agent does (no curl, no direct HTTP).</summary>
public sealed class McpHarness
{
    private readonly DevCraftMcpServer _server;
    private int _id;

    public McpHarness(ServiceFactory factory)
    {
        var tokenFile = Path.Combine(factory.DataFolder, "api-token");
        _server = new DevCraftMcpServer(new McpServerOptions("http://localhost", tokenFile, factory.Root), factory.Server.CreateHandler());
    }

    /// <summary>Every raw JSON-RPC response line this harness received.</summary>
    public List<string> Lines { get; } = [];

    public async Task<JsonObject> SendAsync(string method, JsonObject? parameters = null)
    {
        var message = new JsonObject { ["jsonrpc"] = "2.0", ["id"] = ++_id, ["method"] = method };
        if (parameters is not null)
        {
            message["params"] = parameters;
        }

        var line = await _server.HandleAsync(message.ToJsonString());
        Lines.Add(line!);
        return JsonNode.Parse(line!)!.AsObject();
    }

    /// <summary>Calls <c>devcraft_request</c> and returns the result text and error flag.</summary>
    public async Task<(string Text, bool IsError)> RequestAsync(string path, string method = "GET", JsonNode? body = null, string? continuation = null)
    {
        var arguments = new JsonObject { ["method"] = method, ["path"] = path };
        if (body is not null)
        {
            arguments["body"] = body;
        }

        if (continuation is not null)
        {
            arguments["continuation"] = continuation;
        }

        var response = await SendAsync("tools/call", new JsonObject { ["name"] = DevCraftMcpServer.RequestTool, ["arguments"] = arguments });
        var result = response["result"]!;
        return (result["content"]![0]!["text"]!.GetValue<string>(), result["isError"]!.GetValue<bool>());
    }
}
