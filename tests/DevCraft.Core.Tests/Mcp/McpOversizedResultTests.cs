using System.Net;
using System.Text.Json.Nodes;
using DevCraft.Core.Retrieval;

namespace DevCraft.Core.Tests.McpGuard;

public class McpOversizedResultTests
{
    private const int LineAllowance = 200; // JSON-RPC id and wrapper beyond the tool result itself

    [Fact]
    public async Task OversizedGetIsStructuredNotTruncated()
    {
        var body = "{\"data\":\"" + new string('x', 300_000) + "\"}";
        using var mcp = new McpTestServer(_ => (HttpStatusCode.OK, body));

        var (text, isError, bytes) = await mcp.CallAsync("/api/workitems");

        Assert.False(isError);
        Assert.DoesNotContain("[truncated", text);
        var notice = JsonNode.Parse(text)!.AsObject();
        Assert.False(notice["complete"]!.GetValue<bool>());
        Assert.Equal(200, notice["status"]!.GetValue<int>());
        Assert.Equal(body.Length, notice["totalBytes"]!.GetValue<int>());
        Assert.False(string.IsNullOrEmpty(notice["continuation"]!.GetValue<string>()));
        Assert.Contains("continuation", notice["next"]!.GetValue<string>());
        Assert.True(bytes <= ResponseBudget.MaxResultBytes + LineAllowance, $"{bytes} bytes");
    }

    /// <summary>
    /// A service body cut to exactly the budget (escaping-heavy, as a lossless chunk can be) comes back inline: the
    /// envelope allowance already covers the status line, so it is not counted twice (found by WI-132 TEST-206).
    /// </summary>
    [Fact]
    public async Task BodyAtTheServiceBudgetStaysInline()
    {
        var builder = new System.Text.StringBuilder("{\"text\":\"");
        while (DevCraft.Core.Retrieval.ResponseBudget.McpSize(builder + "\\\"\"}") <= DevCraft.Core.Retrieval.ResponseBudget.MaxResultBytes)
        {
            builder.Append("\\\"");
        }

        var body = builder.ToString()[..^2] + "\"}";
        Assert.True(DevCraft.Core.Retrieval.ResponseBudget.Fits(body));
        Assert.True(DevCraft.Core.Retrieval.ResponseBudget.McpSize(body) > DevCraft.Core.Retrieval.ResponseBudget.MaxResultBytes - 20);
        using var mcp = new McpTestServer(_ => (HttpStatusCode.OK, body));

        var (text, isError, lineBytes) = await mcp.CallAsync("/api/features/00000000-0000-0000-0000-000000000001/resources/x");

        Assert.False(isError);
        Assert.StartsWith("HTTP 200", text);
        Assert.True(lineBytes <= DevCraft.Core.Retrieval.ResponseBudget.MaxResultBytes, $"{lineBytes} bytes");
    }

    [Fact]
    public async Task OversizedWriteReportsApplied()
    {
        var echo = "{\"contents\":\"" + new string('y', 100_000) + "\"}";
        using var mcp = new McpTestServer(_ => (HttpStatusCode.OK, echo));

        var (text, isError, bytes) = await mcp.CallAsync("/api/features/f1/docs/Spec", method: "PUT");

        Assert.False(isError);
        var notice = JsonNode.Parse(text)!.AsObject();
        Assert.True(notice["applied"]!.GetValue<bool>());
        Assert.Equal(200, notice["status"]!.GetValue<int>());
        Assert.Equal("/api/features/f1/docs/Spec", notice["followUp"]!.GetValue<string>());
        Assert.Null(notice["continuation"]);
        Assert.Contains("do not repeat", notice["next"]!.GetValue<string>());
        Assert.True(bytes <= ResponseBudget.MaxResultBytes + LineAllowance);
    }

    [Fact]
    public async Task OversizedErrorStaysUnder5000Chars()
    {
        var body = string.Concat(Enumerable.Repeat("\"boom\\\u0001", 10_000));
        using var mcp = new McpTestServer(_ => (HttpStatusCode.InternalServerError, body));

        var (text, isError, _) = await mcp.CallAsync("/api/workitems");

        Assert.True(isError);
        Assert.True(text.Length < ResponseBudget.MaxNoticeChars, $"{text.Length} characters");
        var notice = JsonNode.Parse(text)!.AsObject();
        Assert.Equal(500, notice["status"]!.GetValue<int>());
        Assert.False(notice["complete"]!.GetValue<bool>());
    }

    [Fact]
    public async Task FeatureDetailPointsToManifest()
    {
        var id = Guid.NewGuid();
        using var mcp = new McpTestServer(_ => (HttpStatusCode.OK, "{\"logs\":\"" + new string('z', 120_000) + "\"}"));

        var (text, isError, _) = await mcp.CallAsync($"/api/features/{id}");

        Assert.False(isError);
        var notice = JsonNode.Parse(text)!.AsObject();
        Assert.Null(notice["continuation"]);
        Assert.Null(notice["body"]);
        Assert.Equal($"/api/features/{id}/context", notice["manifest"]!.GetValue<string>());
        Assert.Equal($"/api/features/{id}/logs", notice["logs"]!.GetValue<string>());
    }

    [Fact]
    public async Task SmallResultUnchanged()
    {
        var body = "{\"data\":\"" + new string('s', 1_000) + "\"}";
        using var mcp = new McpTestServer(_ => (HttpStatusCode.OK, body));

        var (text, isError, _) = await mcp.CallAsync("/api/workitems");

        Assert.False(isError);
        Assert.Equal($"HTTP 200 OK\n\n{body}", text);
    }

    [Fact]
    public async Task NoResultContainsToken()
    {
        var body = "{\"data\":\"" + new string('t', 200_000) + "\"}";
        using var mcp = new McpTestServer(request => request.Method == HttpMethod.Get && request.RequestUri!.AbsolutePath.EndsWith("fail")
            ? (HttpStatusCode.InternalServerError, body)
            : (HttpStatusCode.OK, body));

        await mcp.ReadAllAsync("/api/workitems");
        await mcp.CallAsync("/api/workitems", continuation: "unknown:0");
        await mcp.CallAsync("/api/x/fail");
        await mcp.CallAsync("/api/features/f1/docs/Spec", method: "PUT");

        Assert.All(mcp.Lines, line => Assert.DoesNotContain(McpTestServer.Token, line));
    }
}
