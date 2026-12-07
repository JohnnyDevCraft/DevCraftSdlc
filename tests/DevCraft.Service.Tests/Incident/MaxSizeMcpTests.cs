using System.Text;
using DevCraft.Core.Domain;
using DevCraft.Core.FeatureReads;
using DevCraft.Service.Tests.FeatureReads;

namespace DevCraft.Service.Tests.Incident;

/// <summary>
/// Every maximum-size bounded response passes through real MCP serialization whole (WI-8 TEST-905): within the budget,
/// valid JSON, not an error.
/// </summary>
[Collection("Service")]
public sealed class MaxSizeMcpTests : IClassFixture<ServiceFactory>
{
    private readonly ServiceFactory _factory;

    public MaxSizeMcpTests(ServiceFactory factory)
    {
        _factory = factory;
        _factory.CreateClient().Dispose();
    }

    /// <summary>Characters that each cost six bytes when JSON-escaped, mixed with surrogate pairs and line breaks.</summary>
    private static string Worst(int length)
    {
        const string unit = "😀\u0001\"<>&'+\r\n\\é";
        var text = new StringBuilder(length + unit.Length);
        while (text.Length < length)
        {
            text.Append(unit);
        }

        return text.ToString();
    }

    [Fact]
    public async Task AFullIndexPageFits()
    {
        var featureId = FeatureSeed.Feature(_factory);
        FeatureSeed.Comments(_factory, featureId, 50, _ => Worst(2_000));
        var mcp = new ServiceMcp(_factory);

        var page = await mcp.Json(FeatureReadRoutes.Logs(featureId) + "?limit=50");

        Assert.NotEmpty(page["items"]!.AsArray());
        mcp.AssertNoToken();
    }

    [Fact]
    public async Task AFullEntryChunkFits()
    {
        var featureId = FeatureSeed.Feature(_factory);
        var logId = FeatureSeed.Log(_factory, new FeatureLog { FeatureId = featureId, Type = LogType.Comment, Status = FeatureStatus.Approval, Content = Worst(300_000), LogDate = FeatureSeed.Base });
        var mcp = new ServiceMcp(_factory);

        var chunk = await mcp.Json(FeatureReadRoutes.LogEntry(featureId, logId));

        Assert.True(chunk["hasMore"]!.GetValue<bool>());
        mcp.AssertNoToken();
    }

    [Fact]
    public async Task AFullResourceChunkFits()
    {
        var seed = BootstrapSeed.Create(_factory, docContent: Worst(300_000));
        var mcp = new ServiceMcp(_factory);

        var chunk = await mcp.Json(FeatureReadRoutes.Resource(seed.FeatureId, "doc", seed.SpecDocId.ToString()));

        Assert.True(chunk["hasMore"]!.GetValue<bool>());
        mcp.AssertNoToken();
    }

    [Fact]
    public async Task ALargeBootstrapFits()
    {
        var seed = BootstrapSeed.Create(_factory, dossier: Worst(300_000), docContent: Worst(50_000), docCount: 60);
        FeatureSeed.Comments(_factory, seed.FeatureId, 60, _ => Worst(2_000));
        var mcp = new ServiceMcp(_factory);

        var bootstrap = await mcp.Json(FeatureReadRoutes.Bootstrap(seed.FeatureId));

        Assert.NotNull(bootstrap["manifest"]);
        mcp.AssertNoToken();
    }

    [Fact]
    public async Task AFullHandoffPageFits()
    {
        var history = LongHistory.Create(_factory, 1, 10);
        FeatureSeed.Comments(_factory, history.FeatureId, 60, _ => Worst(2_000), DateTime.UtcNow.AddYears(1));
        var mcp = new ServiceMcp(_factory);

        var page = await mcp.Json(FeatureReadRoutes.Handoff(history.FeatureId, history.RunId));

        Assert.True(page["hasMore"]!.GetValue<bool>());
        mcp.AssertNoToken();
    }
}
