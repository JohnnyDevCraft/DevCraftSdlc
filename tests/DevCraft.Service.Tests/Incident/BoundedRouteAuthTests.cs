using System.Net;
using System.Net.Http.Headers;
using DevCraft.Core.FeatureReads;
using DevCraft.Service.Tests.FeatureReads;

namespace DevCraft.Service.Tests.Incident;

/// <summary>Every bounded read route needs the bearer token (WI-8 TEST-906).</summary>
[Collection("Service")]
public sealed class BoundedRouteAuthTests : IClassFixture<ServiceFactory>
{
    private readonly ServiceFactory _factory;

    public BoundedRouteAuthTests(ServiceFactory factory)
    {
        _factory = factory;
        _factory.CreateClient().Dispose();
    }

    public static TheoryData<string> Routes => new() { "logs", "summary", "entry", "bootstrap", "resource", "handoff" };

    private string Path(string route)
    {
        var featureId = FeatureSeed.Feature(_factory);
        var logId = FeatureSeed.Comments(_factory, featureId, 1)[0];
        return route switch
        {
            "logs" => FeatureReadRoutes.Logs(featureId),
            "summary" => FeatureReadRoutes.LogSummary(featureId),
            "entry" => FeatureReadRoutes.LogEntry(featureId, logId),
            "bootstrap" => FeatureReadRoutes.Bootstrap(featureId),
            "resource" => FeatureReadRoutes.Resource(featureId, "workitem", "description"),
            _ => FeatureReadRoutes.Handoff(featureId),
        };
    }

    [Theory]
    [MemberData(nameof(Routes))]
    public async Task WithoutATokenTheRouteAnswers401(string route)
    {
        var response = await _factory.CreateClient().GetAsync(Path(route));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [MemberData(nameof(Routes))]
    public async Task WithAWrongTokenTheRouteAnswers401(string route)
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "wrong-token");

        var response = await client.GetAsync(Path(route));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
