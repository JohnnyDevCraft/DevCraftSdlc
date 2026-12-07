using DevCraft.Core.FeatureReads;
using DevCraft.Core.Mcp;

namespace DevCraft.Service.Tests.Incident;

/// <summary>The incident (WI-8 R12.1) through the path an agent uses: the DevCraft MCP server over the real service.</summary>
[Collection("Service")]
public sealed class IncidentTests : IClassFixture<ServiceFactory>
{
    private readonly ServiceFactory _factory;

    public IncidentTests(ServiceFactory factory)
    {
        _factory = factory;
        _factory.CreateClient().Dispose();
    }

    [Fact]
    public async Task TheReturnedRunReadsTheThreeNewestEntriesExactly()
    {
        var history = LongHistory.Incident(_factory);
        var mcp = new ServiceMcp(_factory);
        var (code, security, back) = history.Last;

        var bootstrap = await mcp.Json(FeatureReadRoutes.Bootstrap(history.FeatureId, history.RunId));
        var handoff = await mcp.AllItems(bootstrap["handoff"]!["path"]!.GetValue<string>());

        Assert.Subset(ServiceMcp.Ids(handoff).ToHashSet(), new[] { code, security, back }.ToHashSet());
        foreach (var id in new[] { code, security, back })
        {
            var path = handoff.Single(i => i["id"]!.GetValue<Guid>() == id)["path"]!.GetValue<string>();
            Assert.Equal(history.Content(id), await mcp.ReadAll(path));
        }

        mcp.AssertNoToken();
    }

    [Fact]
    public async Task TheThreeAreTheNewestEntriesOfTheLogIndex()
    {
        var history = LongHistory.Incident(_factory);
        var mcp = new ServiceMcp(_factory);
        var (code, security, back) = history.Last;

        var page = await mcp.Json(FeatureReadRoutes.Logs(history.FeatureId));

        var newest = ServiceMcp.Ids(page["items"]!.AsArray().Select(i => i!.AsObject())).Where(id => id != ServiceMcp.Ids(page["items"]!.AsArray().Select(i => i!.AsObject()))[0]).Take(3);
        Assert.Equal([back, security, code], newest);
        mcp.AssertNoToken();
    }

    [Fact]
    public async Task TheFullContextIsRefusedNotClipped()
    {
        var history = LongHistory.Incident(_factory);
        var mcp = new ServiceMcp(_factory);

        var result = await mcp.Call($"/api/features/{history.FeatureId}/context");

        Assert.True(ServiceMcp.IsError(result));
        var text = ServiceMcp.Text(result);
        Assert.Contains(DevCraftMcpServer.ResponseTooLarge, text, StringComparison.Ordinal);
        Assert.Contains(FeatureReadRoutes.Bootstrap(history.FeatureId), text, StringComparison.Ordinal);
        Assert.DoesNotContain("Cycle 1:", text, StringComparison.Ordinal);
        mcp.AssertNoToken();
    }
}
