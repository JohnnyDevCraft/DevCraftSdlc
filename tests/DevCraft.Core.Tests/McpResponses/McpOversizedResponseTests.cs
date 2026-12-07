using System.Text;
using System.Text.Json.Nodes;
using DevCraft.Core.Mcp;

namespace DevCraft.Core.Tests.McpResponses;

public class McpOversizedResponseTests
{
    private static readonly Guid Feature = Guid.Parse("8fa9ce33-3412-4c29-b6c0-524b9e704637");

    private static string Marked(int length) => "START-MARK" + new string('x', length / 2) + "MIDDLE-MARK" + new string('y', length / 2) + "END-MARK";

    [Fact]
    public async Task AnOversizedOkResponseIsAnError()
    {
        using var mcp = new McpHarness(new string('a', DevCraftMcpServer.BodyLimit + 1));

        var result = await mcp.Request("/api/workitems");

        Assert.True(McpHarness.IsError(result));
        Assert.Equal("response_too_large", JsonNode.Parse(McpHarness.Text(result))!["error"]!.GetValue<string>());
    }

    [Fact]
    public async Task NoPartOfAnOversizedBodyIsReturned()
    {
        using var mcp = new McpHarness(Marked(DevCraftMcpServer.BodyLimit));

        var text = McpHarness.Text(await mcp.Request("/api/workitems"));

        Assert.DoesNotContain("START-MARK", text, StringComparison.Ordinal);
        Assert.DoesNotContain("MIDDLE-MARK", text, StringComparison.Ordinal);
        Assert.DoesNotContain("END-MARK", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheErrorIsSmallMachineReadableJson()
    {
        using var mcp = new McpHarness(new string('a', 300_000));

        var text = McpHarness.Text(await mcp.Request($"/api/features/{Feature}/context"));
        var error = JsonNode.Parse(text)!.AsObject();

        Assert.True(Encoding.UTF8.GetByteCount(text) < 2_048, $"The error is {Encoding.UTF8.GetByteCount(text)} bytes.");
        Assert.Equal(200, error["status"]!.GetValue<int>());
        Assert.Equal("GET", error["method"]!.GetValue<string>());
        Assert.Equal($"/api/features/{Feature}/context", error["path"]!.GetValue<string>());
        Assert.True(error["size"]!.GetValue<int>() > DevCraftMcpServer.BodyLimit);
        Assert.Equal(DevCraftMcpServer.BodyLimit, error["limit"]!.GetValue<int>());
        Assert.Equal("utf8-bytes", error["unit"]!.GetValue<string>());
        Assert.NotEmpty(error["suggestions"]!.AsArray());
    }

    [Fact]
    public async Task TheErrorAndDiagnosticCarryNoQueryValues()
    {
        using var mcp = new McpHarness(new string('a', 300_000));

        var text = McpHarness.Text(await mcp.Request("/api/workitems?access_token=sekrit-value&cursor=cursor-value"));
        var diagnostic = mcp.Diagnostics.ToString();

        Assert.DoesNotContain("sekrit-value", text, StringComparison.Ordinal);
        Assert.DoesNotContain("cursor-value", text, StringComparison.Ordinal);
        Assert.DoesNotContain("sekrit-value", diagnostic, StringComparison.Ordinal);
        Assert.DoesNotContain("cursor-value", diagnostic, StringComparison.Ordinal);
        Assert.Equal("/api/workitems", JsonNode.Parse(text)!["path"]!.GetValue<string>());
    }

    [Fact]
    public async Task TheCapCountsUtf8BytesNotCharacters()
    {
        using var multibyte = new McpHarness(new string('é', 150_000));
        using var ascii = new McpHarness(new string('a', 199_000));

        Assert.True(McpHarness.IsError(await multibyte.Request("/api/workitems")));
        Assert.False(McpHarness.IsError(await ascii.Request("/api/workitems")));
    }

    [Fact]
    public async Task AResponseAtTheLimitPassesUnchanged()
    {
        var body = McpHarness.BodyForToolText(DevCraftMcpServer.BodyLimit);
        using var mcp = new McpHarness(body);

        var result = await mcp.Request("/api/workitems");

        Assert.False(McpHarness.IsError(result));
        Assert.Equal("HTTP 200 OK\n\n" + body, McpHarness.Text(result));
    }

    [Fact]
    public async Task TheDiagnosticNamesTheRequestAndSizesOnly()
    {
        using var mcp = new McpHarness("BODY-MARK " + McpHarness.Token + new string('a', 300_000));

        await mcp.Request("/api/workitems?x=1");
        var diagnostic = mcp.Diagnostics.ToString();

        Assert.Contains("GET", diagnostic, StringComparison.Ordinal);
        Assert.Contains("/api/workitems", diagnostic, StringComparison.Ordinal);
        Assert.Contains("200", diagnostic, StringComparison.Ordinal);
        Assert.Contains(DevCraftMcpServer.BodyLimit.ToString(), diagnostic, StringComparison.Ordinal);
        Assert.DoesNotContain("BODY-MARK", diagnostic, StringComparison.Ordinal);
        Assert.DoesNotContain(McpHarness.Token, diagnostic, StringComparison.Ordinal);
        Assert.Single(diagnostic.Split('\n', StringSplitOptions.RemoveEmptyEntries));
    }

    [Fact]
    public async Task FeaturePathsGetFeatureSpecificSuggestions()
    {
        using var mcp = new McpHarness(new string('a', 300_000));

        var suggestions = JsonNode.Parse(McpHarness.Text(await mcp.Request($"/api/features/{Feature}/context")))!["suggestions"]!.ToJsonString();

        Assert.Contains($"/api/features/{Feature}/bootstrap", suggestions, StringComparison.Ordinal);
        Assert.Contains($"/api/features/{Feature}/handoff", suggestions, StringComparison.Ordinal);
        Assert.Contains($"/api/features/{Feature}/logs", suggestions, StringComparison.Ordinal);
    }

    [Fact]
    public async Task OtherPathsGetTheGenericHint()
    {
        using var mcp = new McpHarness(new string('a', 300_000));

        var suggestions = JsonNode.Parse(McpHarness.Text(await mcp.Request("/api/workitems")))!["suggestions"]!.ToJsonString();

        Assert.Contains(DevCraftMcpServer.ReferenceTool, suggestions, StringComparison.Ordinal);
        Assert.DoesNotContain("/bootstrap", suggestions, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheInstructionsNameTheBoundedReadOrder()
    {
        using var mcp = new McpHarness("{}");

        var instructions = (await mcp.Send("initialize"))["instructions"]!.GetValue<string>();

        foreach (var phrase in new[] { "/bootstrap", "/handoff", "/logs", "hasMore", "response_too_large" })
        {
            Assert.Contains(phrase, instructions, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task TheRequestToolAdvertisesItsResultSize()
    {
        using var mcp = new McpHarness("{}");

        var tool = (await mcp.Send("tools/list"))["tools"]!.AsArray().Single(t => t!["name"]!.GetValue<string>() == DevCraftMcpServer.RequestTool)!;

        Assert.Equal(DevCraftMcpServer.BodyLimit, tool["_meta"]!["anthropic/maxResultSizeChars"]!.GetValue<int>());
    }

    [Fact]
    public async Task MaxResponseBytesLowersTheCap()
    {
        using var over = new McpHarness(McpHarness.BodyForToolText(40_001), args: ["--max-response-bytes", "40000"]);
        using var at = new McpHarness(McpHarness.BodyForToolText(40_000), args: ["--max-response-bytes", "40000"]);

        var refused = await over.Request("/api/workitems");

        Assert.True(McpHarness.IsError(refused));
        Assert.Equal(40_000, JsonNode.Parse(McpHarness.Text(refused))!["limit"]!.GetValue<int>());
        Assert.False(McpHarness.IsError(await at.Request("/api/workitems")));
    }

    [Fact]
    public void MaxResponseBytesAboveTheBodyLimitIsCapped()
    {
        using var mcp = new McpHarness("{}", args: ["--max-response-bytes", "900000"]);

        Assert.Equal(DevCraftMcpServer.BodyLimit, mcp.Options.MaxResponseBytes);
    }

    [Fact]
    public void AnInvalidMaxResponseBytesFallsBackToTheDefaultWithAReason()
    {
        using var mcp = new McpHarness("{}", args: ["--max-response-bytes", "lots"]);

        Assert.Equal(DevCraftMcpServer.BodyLimit, mcp.Options.MaxResponseBytes);
        Assert.Contains("--max-response-bytes", mcp.Options.ArgumentError, StringComparison.Ordinal);
    }
}
