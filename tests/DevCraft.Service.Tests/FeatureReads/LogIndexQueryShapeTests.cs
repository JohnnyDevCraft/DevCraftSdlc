using DevCraft.Core.FeatureReads;

namespace DevCraft.Service.Tests.FeatureReads;

/// <summary>An index page reads only that page's rows (WI-8 TEST-207).</summary>
[Collection("Service")]
public sealed class LogIndexQueryShapeTests : IClassFixture<ServiceFactory>
{
    private readonly ServiceFactory _factory;

    public LogIndexQueryShapeTests(ServiceFactory factory)
    {
        _factory = factory;
        _factory.CreateClient().Dispose();
    }

    [Fact]
    public async Task AnIndexPageNeverSelectsTheWholeLog()
    {
        var featureId = FeatureSeed.Feature(_factory);
        FeatureSeed.Comments(_factory, featureId, 200);
        var capture = new CapturingDbFactory(_factory.DataFolder);
        var reads = new FeatureReadService(capture, _factory.Token, LogCursor.CreateRandom());

        var result = await reads.ListLogsAsync(featureId, LogIndexRequest.Default);

        Assert.NotNull(result.Value);
        var logSelects = capture.Commands.Where(c => c.Contains("\"FeatureLogs\"", StringComparison.Ordinal) && !c.Contains("COUNT(", StringComparison.Ordinal)).ToList();
        Assert.NotEmpty(logSelects);
        Assert.All(logSelects, c => Assert.Contains("LIMIT", c, StringComparison.Ordinal));
    }
}
