using System.Text;
using System.Text.Json.Nodes;
using DevCraft.Core.FeatureReads;
using DevCraft.Core.Mcp;

namespace DevCraft.Service.Tests.Incident;

/// <summary>
/// The DevCraft MCP server wired to the in-memory service (WI-8 TASK-901): every call goes through
/// <c>tools/call devcraft_request</c> exactly as an agent's does, with the factory's token file.
/// </summary>
public sealed class ServiceMcp
{
    private readonly DevCraftMcpServer _server;

    public ServiceMcp(ServiceFactory factory)
    {
        Token = factory.Token;
        var options = new McpServerOptions("http://localhost", Path.Combine(factory.DataFolder, "api-token"), factory.Root);
        _server = new DevCraftMcpServer(options, factory.Server.CreateHandler(), Diagnostics);
    }

    public string Token { get; }

    public StringWriter Diagnostics { get; } = new();

    /// <summary>Every tool text this helper returned, for the "no token anywhere" checks.</summary>
    public List<string> Texts { get; } = [];

    public async Task<JsonObject> Call(string path)
    {
        var message = new JsonObject
        {
            ["jsonrpc"] = "2.0",
            ["id"] = 1,
            ["method"] = "tools/call",
            ["params"] = new JsonObject { ["name"] = DevCraftMcpServer.RequestTool, ["arguments"] = new JsonObject { ["path"] = path } },
        };
        var result = JsonNode.Parse((await _server.HandleAsync(message.ToJsonString()))!)!["result"]!.AsObject();
        Texts.Add(Text(result));
        return result;
    }

    public static string Text(JsonObject result) => result["content"]![0]!["text"]!.GetValue<string>();

    public static bool IsError(JsonObject result) => result["isError"]!.GetValue<bool>();

    /// <summary>Calls <paramref name="path"/>, asserts a whole, in-budget 200 and returns the parsed body.</summary>
    public async Task<JsonObject> Json(string path)
    {
        var result = await Call(path);
        var text = Text(result);
        Assert.False(IsError(result), text.Length > 300 ? text[..300] : text);
        Assert.True(Encoding.UTF8.GetByteCount(text) <= ResponseBudget.MaxToolTextBytes, $"Tool text is {Encoding.UTF8.GetByteCount(text)} bytes.");
        Assert.StartsWith("HTTP 200 OK\n\n", text, StringComparison.Ordinal);
        return JsonNode.Parse(text["HTTP 200 OK\n\n".Length..])!.AsObject();
    }

    /// <summary>Reads every chunk of an entry or resource and returns the rebuilt text.</summary>
    public async Task<string> ReadAll(string path)
    {
        var text = new StringBuilder();
        var next = path;
        while (true)
        {
            var chunk = await Json(next);
            text.Append(chunk["content"]!.GetValue<string>());
            if (!chunk["hasMore"]!.GetValue<bool>())
            {
                Assert.Equal(chunk["totalLength"]!.GetValue<int>(), text.Length);
                return text.ToString();
            }

            next = $"{path}{(path.Contains('?') ? '&' : '?')}offset={chunk["nextOffset"]!.GetValue<int>()}";
        }
    }

    /// <summary>Follows a paged route's <c>nextCursor</c> until <c>hasMore</c> is false; returns every item.</summary>
    public async Task<List<JsonObject>> AllItems(string path)
    {
        var items = new List<JsonObject>();
        var next = path;
        while (true)
        {
            var page = await Json(next);
            items.AddRange(page["items"]!.AsArray().Select(i => i!.AsObject()));
            if (!page["hasMore"]!.GetValue<bool>())
            {
                return items;
            }

            next = $"{path}{(path.Contains('?') ? '&' : '?')}cursor={Uri.EscapeDataString(page["nextCursor"]!.GetValue<string>())}";
        }
    }

    public static List<Guid> Ids(IEnumerable<JsonObject> items) => items.Select(i => i["id"]!.GetValue<Guid>()).ToList();

    /// <summary>No tool text or diagnostic line produced through this helper holds the token.</summary>
    public void AssertNoToken()
    {
        Assert.All(Texts, text => Assert.DoesNotContain(Token, text, StringComparison.Ordinal));
        Assert.DoesNotContain(Token, Diagnostics.ToString(), StringComparison.Ordinal);
    }
}
