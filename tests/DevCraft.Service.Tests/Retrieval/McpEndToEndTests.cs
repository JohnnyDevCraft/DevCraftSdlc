using System.Text;
using System.Text.Json.Nodes;
using DevCraft.Core.Domain;
using DevCraft.Service.Tests.Fixtures;

namespace DevCraft.Service.Tests.Retrieval;

/// <summary>
/// WI-132 TEST-200 to TEST-204 and TEST-206: the reproduced defect is fixed end to end through MCP alone, every Feature
/// log is reachable, the client is provider neutral, and service pages never need the generic continuation.
/// </summary>
[Collection("Service")]
public class McpEndToEndTests : IClassFixture<ServiceFactory>
{
    private readonly ServiceFactory _factory;

    public McpEndToEndTests(ServiceFactory factory)
    {
        _factory = factory;
        _factory.CreateClient().Dispose();
    }

    private static readonly string[] Corrections =
        [LongHistoryFeature.CodeReviewCorrection, LongHistoryFeature.SecurityReviewCorrection, LongHistoryFeature.ReturnCorrection];

    private Guid ImplementationRun(Guid featureId) => _factory.WithDb(db =>
    {
        var run = new AgentRun { Kind = AgentRunKind.StepAgent, FeatureId = featureId, Status = FeatureStatus.Implementation };
        db.AgentRuns.Add(run);
        db.SaveChanges();
        return run.Id;
    });

    /// <summary>The AC1 flow: manifest, required logs newest first, each read in full; returns the texts read.</summary>
    private static async Task<List<string>> ReadNewestFeedbackAsync(McpAgent agent, Guid featureId, Guid runId)
    {
        var manifest = await agent.OkAsync($"/api/features/{featureId}/context?runId={runId}");
        var required = await agent.CollectionAsync(manifest, "requiredLogs");
        var texts = new List<string>();
        foreach (var log in required.Take(3))
        {
            texts.Add(await agent.TextAsync(log["url"]!.GetValue<string>()));
        }

        return texts;
    }

    [Fact]
    public async Task FreshAgentReadsNewestFeedbackInFullOverMcp()
    {
        var featureId = LongHistoryFeature.Seed(_factory);
        var runId = ImplementationRun(featureId);
        var agent = new McpAgent(new McpHarness(_factory));

        var texts = await ReadNewestFeedbackAsync(agent, featureId, runId);

        Assert.All(Corrections, c => Assert.Contains(texts, t => t.Contains(c, StringComparison.Ordinal)));
        Assert.Equal(0, agent.Continuations);
    }

    [Fact]
    public async Task RequiredSetPresentInManifestFor251539()
    {
        var featureId = LongHistoryFeature.Seed(_factory);
        var newest = _factory.WithDb(db => db.FeatureLogs.Where(l => l.FeatureId == featureId).OrderByDescending(l => l.Sequence).Take(3).Select(l => l.Id).ToList());
        var agent = new McpAgent(new McpHarness(_factory));

        var manifest = await agent.OkAsync($"/api/features/{featureId}/context?runId={ImplementationRun(featureId)}");

        var firstPage = manifest["collections"]!.AsArray().Single(c => c!["name"]!.GetValue<string>() == "requiredLogs")!["items"]!.AsArray()
            .Select(i => i!["id"]!.GetValue<Guid>()).ToList();
        Assert.Equal(newest, firstPage.Take(3));
    }

    [Theory]
    [InlineData("2024-11-05")]
    [InlineData("2025-06-18")]
    public async Task ProviderNeutralClientWithinLimits(string protocol)
    {
        var featureId = LongHistoryFeature.Seed(_factory);
        var mcp = new McpHarness(_factory);
        var initialized = await mcp.SendAsync("initialize", new JsonObject
        {
            ["protocolVersion"] = protocol,
            ["capabilities"] = new JsonObject(),
            ["clientInfo"] = new JsonObject { ["name"] = "generic-json-rpc", ["version"] = "1.0" },
        });
        Assert.Equal(protocol, initialized["result"]!["protocolVersion"]!.GetValue<string>());
        var tools = await mcp.SendAsync("tools/list");
        Assert.Contains(tools["result"]!["tools"]!.AsArray(), t => t!["name"]!.GetValue<string>() == DevCraft.Core.Mcp.DevCraftMcpServer.RequestTool);

        var texts = await ReadNewestFeedbackAsync(new McpAgent(mcp), featureId, ImplementationRun(featureId));

        Assert.All(Corrections, c => Assert.Contains(texts, t => t.Contains(c, StringComparison.Ordinal)));
        Assert.All(mcp.Lines, l => Assert.True(Encoding.UTF8.GetByteCount(l) <= DevCraft.Core.Retrieval.ResponseBudget.MaxResultBytes));
    }

    [Fact]
    public async Task LargeWorkItemThroughGenericContinuation()
    {
        var description = string.Concat(Enumerable.Range(0, 6_000).Select(i => $"Line {i}: \"quoted\" \\ back 中文 😀\n"));
        var workItemId = _factory.WithDb(db =>
        {
            var item = new WorkItem { Name = "Huge item", Number = (db.WorkItems.Max(w => (int?)w.Number) ?? 0) + 1, Status = WorkItemStatus.InProgress, Description = description };
            db.WorkItems.Add(item);
            db.SaveChanges();
            return item.Id;
        });
        var agent = new McpAgent(new McpHarness(_factory));

        var body = await agent.ContinuedAsync($"/api/workitems/{workItemId}");

        Assert.True(agent.Continuations > 0);
        Assert.Equal(description, JsonNode.Parse(body)!["description"]!.GetValue<string>());
    }

    [Fact]
    public async Task ServicePagesNeverNeedGenericContinuation()
    {
        var featureId = LongHistoryFeature.Seed(_factory);
        _factory.WithDb(db =>
        {
            db.FeatureDocs.Add(new FeatureDoc { FeatureId = featureId, Type = FileType.Research, Contents = string.Concat(Enumerable.Repeat("\\\"\\\\\"\u0001\t\"", 40_000)) });
            return db.SaveChanges();
        });
        RetrievalSeed.Bulk(_factory, featureId, 400, i => $"bulk {i} " + new string('é', 300));
        var agent = new McpAgent(new McpHarness(_factory));

        var manifest = await agent.OkAsync($"/api/features/{featureId}/context");
        foreach (var collection in manifest["collections"]!.AsArray().Select(c => c!["name"]!.GetValue<string>()))
        {
            foreach (var item in await agent.CollectionAsync(manifest, collection))
            {
                await agent.TextAsync(item["url"]!.GetValue<string>());
            }
        }

        string? next = $"/api/features/{featureId}/logs";
        while (next is not null)
        {
            var page = await agent.OkAsync(next);
            next = page["next"]?.GetValue<string>();
        }

        Assert.Equal(0, agent.Continuations);
        Assert.True(agent.Calls > 100);
    }
}
