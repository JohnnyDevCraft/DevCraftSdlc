using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using DevCraft.Core.Mcp;

namespace DevCraft.Core.Tests.McpGuard;

/// <summary>An MCP server over a scripted fake API, with helpers that read tool results (WI-132 phase 2).</summary>
internal sealed class McpTestServer : IDisposable
{
    public const string Token = "tok-oversized-0123456789abcdef0123456789";

    private readonly TestDirectory _directory = new();
    private int _id;

    public McpTestServer(Func<HttpRequestMessage, (HttpStatusCode Status, string Body)> respond)
    {
        File.WriteAllText(_directory.File("api-token"), Token + "\n");
        Handler = new RecordingHttpHandler(request =>
        {
            var (status, body) = respond(request);
            return new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        });
        Server = new DevCraftMcpServer(new McpServerOptions("http://127.0.0.1:5517", _directory.File("api-token"), _directory.Path), Handler, Clock);
    }

    public FakeClock Clock { get; } = new();

    public RecordingHttpHandler Handler { get; }

    public DevCraftMcpServer Server { get; }

    /// <summary>Raw JSON-RPC lines, to measure the serialized result size.</summary>
    public List<string> Lines { get; } = [];

    public async Task<(string Text, bool IsError, int LineBytes)> CallAsync(string path, string method = "GET", string? continuation = null)
    {
        var arguments = new JsonObject { ["method"] = method, ["path"] = path };
        if (continuation is not null)
        {
            arguments["continuation"] = continuation;
        }

        var message = new JsonObject
        {
            ["jsonrpc"] = "2.0", ["id"] = ++_id, ["method"] = "tools/call",
            ["params"] = new JsonObject { ["name"] = DevCraftMcpServer.RequestTool, ["arguments"] = arguments },
        };
        var line = (await Server.HandleAsync(message.ToJsonString()))!;
        Lines.Add(line);
        var result = JsonNode.Parse(line)!["result"]!;
        return (result["content"]![0]!["text"]!.GetValue<string>(), result["isError"]!.GetValue<bool>(), Encoding.UTF8.GetByteCount(line));
    }

    /// <summary>Follows continuation tokens from a first oversized GET until the body is complete.</summary>
    public async Task<(string Body, List<int> Sizes)> ReadAllAsync(string path)
    {
        var sizes = new List<int>();
        var builder = new StringBuilder();
        string? continuation = null;
        for (var guard = 0; guard < 1_000; guard++)
        {
            var (text, isError, bytes) = await CallAsync(path, continuation: continuation);
            Assert.False(isError, text);
            sizes.Add(bytes);
            var notice = JsonNode.Parse(text)!.AsObject();
            builder.Append(notice["body"]!.GetValue<string>());
            if (notice["complete"]!.GetValue<bool>())
            {
                return (builder.ToString(), sizes);
            }

            continuation = notice["continuation"]!.GetValue<string>();
        }

        throw new InvalidOperationException("continuation never completed");
    }

    public void Dispose() => _directory.Dispose();
}
