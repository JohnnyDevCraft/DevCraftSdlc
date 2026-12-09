using System.Net;
using System.Reflection;
using System.Text;
using System.Text.Json.Nodes;
using DevCraft.Core.Mcp;
using DevCraft.Core.Retrieval;

namespace DevCraft.Core.Tests.McpGuard;

public class McpContinuationTests
{
    private const int LineAllowance = 200;

    public static TheoryData<string> Bodies() => new()
    {
        "{\"a\":\"" + new string('a', 250_000) + "\"}",
        "{\"cjk\":\"" + string.Concat(Enumerable.Repeat("中文字符", 30_000)) + "\"}",
        "{\"emoji\":\"" + string.Concat(Enumerable.Repeat("😀🎉", 40_000)) + "\"}",
        "{\"esc\":\"" + string.Concat(Enumerable.Repeat("\\\"\\\\\\n", 40_000)) + "\"}",
    };

    [Theory]
    [MemberData(nameof(Bodies))]
    public async Task FollowingContinuationRebuildsBodyExactly(string body)
    {
        using var mcp = new McpTestServer(_ => (HttpStatusCode.OK, body));

        var (rebuilt, sizes) = await mcp.ReadAllAsync("/api/workitems/1");

        Assert.Equal(body, rebuilt);
        Assert.True(sizes.Count > 1);
        Assert.All(sizes, s => Assert.True(s <= ResponseBudget.MaxResultBytes + LineAllowance, $"{s} bytes"));
        Assert.Single(mcp.Handler.Requests); // later chunks come from the cached snapshot
    }

    [Fact]
    public async Task ExpiredTokenReturnsStaleError()
    {
        using var mcp = new McpTestServer(_ => (HttpStatusCode.OK, "{\"a\":\"" + new string('a', 100_000) + "\"}"));
        var (first, _, _) = await mcp.CallAsync("/api/workitems/1");
        var token = JsonNode.Parse(first)!["continuation"]!.GetValue<string>();

        mcp.Clock.Advance(TimeSpan.FromMinutes(16));
        var (text, isError, _) = await mcp.CallAsync("/api/workitems/1", continuation: token);

        Assert.True(isError);
        Assert.True(text.Length < ResponseBudget.MaxNoticeChars);
        Assert.Contains("repeat", text);
        Assert.Contains("/api/workitems/1", text);
        Assert.DoesNotContain("aaaa", text);
    }

    [Fact]
    public void StoreIsBoundedByEntriesAndBytes()
    {
        var clock = new FakeClock();
        var store = new ContinuationStore(clock);
        var tokens = Enumerable.Range(0, 5).Select(i => store.Add($"/api/x/{i}", 200, "OK", new string('b', 1_000_000))).ToList();

        Assert.Null(store.Find(tokens[0]));
        Assert.NotNull(store.Find(tokens[4]));
        Assert.True(store.Count <= ContinuationStore.MaxEntries);

        var big = Enumerable.Range(0, 3).Select(i => store.Add($"/api/y/{i}", 200, "OK", new string('c', 3_000_000))).ToList();
        Assert.True(store.TotalBytes <= ContinuationStore.MaxBytes, $"{store.TotalBytes} bytes");
        Assert.NotNull(store.Find(big[2]));
    }

    [Fact]
    public async Task StoreNeverHoldsToken()
    {
        using var mcp = new McpTestServer(_ => (HttpStatusCode.OK, "{\"a\":\"" + new string('a', 100_000) + "\"}"));
        await mcp.CallAsync("/api/workitems/1");

        var store = (ContinuationStore)typeof(DevCraftMcpServer).GetField("_continuations", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(mcp.Server)!;

        Assert.DoesNotContain(McpTestServer.Token, store.DumpForTests());
    }

    [Fact]
    public async Task LargeWorkItemReadInFullWithinBudget()
    {
        var workItem = new JsonObject { ["id"] = Guid.NewGuid(), ["name"] = "Big", ["dossier"] = new StringBuilder().Insert(0, "Dossier line é 中 😀 \"quoted\"\n", 9_000).ToString() };
        var body = workItem.ToJsonString();
        Assert.True(body.Length > 250_000);
        using var mcp = new McpTestServer(_ => (HttpStatusCode.OK, body));

        var (rebuilt, sizes) = await mcp.ReadAllAsync($"/api/workitems/{workItem["id"]}");

        Assert.Equal(body, rebuilt);
        Assert.All(sizes, s => Assert.True(s <= ResponseBudget.MaxResultBytes + LineAllowance));
    }
}
