using DevCraft.Core.FeatureReads;

namespace DevCraft.Core.Tests.FeatureReads;

public class FeatureReadRoutesTests
{
    private static readonly Guid Feature = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Run = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid Log = Guid.Parse("33333333-3333-3333-3333-333333333333");

    [Fact]
    public void PathsWithoutARunAreTheDocumentedRoutes()
    {
        Assert.Equal($"/api/features/{Feature}/logs", FeatureReadRoutes.Logs(Feature));
        Assert.Equal($"/api/features/{Feature}/logs/summary", FeatureReadRoutes.LogSummary(Feature));
        Assert.Equal($"/api/features/{Feature}/logs/{Log}", FeatureReadRoutes.LogEntry(Feature, Log));
        Assert.Equal($"/api/features/{Feature}/bootstrap", FeatureReadRoutes.Bootstrap(Feature));
        Assert.Equal($"/api/features/{Feature}/resources/doc/{Log}", FeatureReadRoutes.Resource(Feature, "doc", Log.ToString()));
        Assert.Equal($"/api/features/{Feature}/handoff", FeatureReadRoutes.Handoff(Feature));
    }

    [Fact]
    public void PathsWithARunCarryIt()
    {
        Assert.Equal($"/api/features/{Feature}/bootstrap?runId={Run}", FeatureReadRoutes.Bootstrap(Feature, Run));
        Assert.Equal($"/api/features/{Feature}/handoff?runId={Run}", FeatureReadRoutes.Handoff(Feature, Run));
        Assert.Equal($"/api/features/{Feature}/resources/skill/{Log}?runId={Run}", FeatureReadRoutes.Resource(Feature, "skill", Log.ToString(), Run));
    }

    [Fact]
    public void TemplatesMatchTheEndpointRoutes()
    {
        Assert.Equal("/{id:guid}/logs", FeatureReadRoutes.LogsTemplate);
        Assert.Equal("/{id:guid}/logs/summary", FeatureReadRoutes.LogSummaryTemplate);
        Assert.Equal("/{id:guid}/logs/{logId:guid}", FeatureReadRoutes.LogEntryTemplate);
        Assert.Equal("/{id:guid}/bootstrap", FeatureReadRoutes.BootstrapTemplate);
        Assert.Equal("/{id:guid}/resources/{kind}/{resourceId}", FeatureReadRoutes.ResourceTemplate);
        Assert.Equal("/{id:guid}/handoff", FeatureReadRoutes.HandoffTemplate);
    }
}
