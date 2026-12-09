using System.Text;
using System.Text.Json.Nodes;
using DevCraft.Core.Automation;
using DevCraft.Core.Retrieval;

namespace DevCraft.Service.Tests.Fixtures;

/// <summary>
/// A scripted "fresh agent" (WI-132 TASK-202): it reaches DevCraft only through <c>devcraft_request</c>, follows only the
/// URLs, next links and continuation tokens it is given, and checks that every tool result fits the budget.
/// </summary>
public sealed class McpAgent(McpHarness mcp)
{
    /// <summary>Tool results that carried a generic continuation token.</summary>
    public int Continuations { get; private set; }

    public int Calls { get; private set; }

    /// <summary>The HTTP status and JSON body of a GET, asserting it came back inline and within budget.</summary>
    public async Task<(int Status, JsonNode Body)> GetAsync(string path)
    {
        var (text, isError) = await mcp.RequestAsync(path);
        Calls++;
        AssertWithinBudget();
        Assert.True(text.StartsWith("HTTP ", StringComparison.Ordinal), $"{path} came back through the generic continuation: {text[..Math.Min(300, text.Length)]}");
        var split = text.IndexOf("\n\n", StringComparison.Ordinal);
        var status = int.Parse(text[5..8], System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal(status >= 400, isError);
        return (status, JsonNode.Parse(text[(split + 2)..])!);
    }

    public async Task<JsonObject> OkAsync(string path)
    {
        var (status, body) = await GetAsync(path);
        Assert.True(status == 200, $"{path}: {status} {body.ToJsonString()[..Math.Min(400, body.ToJsonString().Length)]}");
        return body.AsObject();
    }

    /// <summary>A body through generic continuation (TASK-202 for non-retrieval endpoints), joining every chunk.</summary>
    public async Task<string> ContinuedAsync(string path)
    {
        var builder = new StringBuilder();
        string? continuation = null;
        var guard = 0;
        do
        {
            Assert.True(++guard < 1_000);
            var (text, _) = await mcp.RequestAsync(path, continuation: continuation);
            Calls++;
            AssertWithinBudget();
            if (text.StartsWith("HTTP ", StringComparison.Ordinal))
            {
                return text[(text.IndexOf("\n\n", StringComparison.Ordinal) + 2)..];
            }

            var chunk = JsonNode.Parse(text)!;
            builder.Append(chunk["body"]!.GetValue<string>());
            continuation = chunk["continuation"]?.GetValue<string>();
            if (continuation is not null)
            {
                Continuations++;
            }
        }
        while (continuation is not null);

        return builder.ToString();
    }

    /// <summary>Every reference in a manifest collection, following next links.</summary>
    public async Task<List<JsonObject>> CollectionAsync(JsonObject manifest, string name)
    {
        var collection = manifest["collections"]!.AsArray().Single(c => c!["name"]!.GetValue<string>() == name)!;
        var items = collection["items"]!.AsArray().Select(i => i!.AsObject()).ToList();
        var next = collection["next"]?.GetValue<string>();
        while (next is not null)
        {
            var page = await OkAsync(next);
            items.AddRange(page["items"]!.AsArray().Select(i => i!.AsObject()));
            next = page["next"]?.GetValue<string>();
        }

        return items;
    }

    /// <summary>The full text behind a URL, following chunk next links; Manager markers are removed per chunk.</summary>
    public async Task<string> TextAsync(string url)
    {
        var builder = new StringBuilder();
        string? next = url;
        while (next is not null)
        {
            var chunk = await OkAsync(next);
            builder.Append(RemoteInstructionText.Unwrap(chunk["text"]!.GetValue<string>()) ?? chunk["text"]!.GetValue<string>());
            next = chunk["complete"]!.GetValue<bool>() ? null : chunk["next"]!.GetValue<string>();
        }

        return builder.ToString();
    }

    private void AssertWithinBudget()
    {
        var line = mcp.Lines[^1];
        var bytes = Encoding.UTF8.GetByteCount(line);
        Assert.True(bytes <= ResponseBudget.MaxResultBytes, $"A tool result was {bytes} bytes.");
        if (line.Contains("\\\"continuation\\\":\\\"", StringComparison.Ordinal))
        {
            Continuations++;
        }
    }
}
