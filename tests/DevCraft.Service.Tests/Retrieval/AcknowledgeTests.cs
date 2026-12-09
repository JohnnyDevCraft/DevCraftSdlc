using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using DevCraft.Core.Domain;
using DevCraft.Service.Tests.Fixtures;

namespace DevCraft.Service.Tests.Retrieval;

/// <summary>WI-132 TEST-162, TEST-171, R4.5, A10: acknowledging needs a recorded full retrieval and is idempotent.</summary>
[Collection("Service")]
public class AcknowledgeTests : IClassFixture<ServiceFactory>
{
    private readonly ServiceFactory _factory;
    private readonly HttpClient _client;
    private readonly ManifestReader _reader;

    public AcknowledgeTests(ServiceFactory factory)
    {
        _factory = factory;
        _client = factory.Authorized();
        _reader = new ManifestReader(_client);
    }

    private async Task<(ManifestSeed.Seeded Seeded, Guid RunId, JsonObject Spec)> Arrange()
    {
        var seeded = ManifestSeed.Full(_factory);
        var runId = ManifestSeed.Run(_factory, seeded.FeatureId, AgentRunKind.StepAgent, seeded.AgentId);
        var manifest = await _reader.GetAsync($"/api/features/{seeded.FeatureId}/context?runId={runId}");
        var spec = (await _reader.CollectionAsync(manifest, "featureDocuments")).Single(d => d["name"]!.GetValue<string>() == "Spec");
        return (seeded, runId, spec);
    }

    private Task<HttpResponseMessage> Acknowledge(Guid runId, params (string Id, string Revision)[] items) =>
        _client.PostAsJsonAsync($"/api/runs/{runId}/acknowledge", new { items = items.Select(i => new { resourceId = i.Id, revision = i.Revision }) });

    [Fact]
    public async Task AcknowledgeIsIdempotentAndRejectsForeignResource()
    {
        var (seeded, runId, spec) = await Arrange();
        var other = ManifestSeed.Full(_factory);
        var foreignDoc = _factory.WithDb(db => db.FeatureDocs.First(d => d.FeatureId == other.FeatureId).Id.ToString());
        await _reader.TextAsync(spec["url"]!.GetValue<string>());
        var item = (spec["id"]!.GetValue<string>(), spec["revision"]!.GetValue<string>());

        var first = await Acknowledge(runId, item);
        var second = await Acknowledge(runId, item);
        var foreign = await Acknowledge(runId, (foreignDoc, "0123456789abcdef"));

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, foreign.StatusCode);
        Assert.Contains("not_in_feature", await foreign.Content.ReadAsStringAsync());
        var row = Assert.Single(_factory.WithDb(db => db.RunResources.Where(r => r.RunId == runId).ToList()));
        Assert.NotNull(row.AcknowledgedAt);
        Assert.NotNull(row.RetrievedAt);
    }

    [Fact]
    public async Task AcknowledgeWithoutRetrievalRejected()
    {
        var (seeded, runId, spec) = await Arrange();
        var item = (spec["id"]!.GetValue<string>(), spec["revision"]!.GetValue<string>());

        var refused = await Acknowledge(runId, item);

        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        var body = JsonNode.Parse(await refused.Content.ReadAsStringAsync())!;
        var rejected = Assert.Single(body["rejected"]!.AsArray())!;
        Assert.Equal("retrieve_first", rejected["code"]!.GetValue<string>());
        Assert.Equal(spec["url"]!.GetValue<string>(), rejected["url"]!.GetValue<string>());

        await _reader.TextAsync(spec["url"]!.GetValue<string>());
        Assert.Equal(HttpStatusCode.OK, (await Acknowledge(runId, item)).StatusCode);

        // R4.10: a retry of the same step inherits the retrieval.
        _factory.WithDb(db => { var r = db.AgentRuns.Single(x => x.Id == runId); r.EndedAt = DateTime.UtcNow; return db.SaveChanges(); });
        var retry = ManifestSeed.Run(_factory, seeded.FeatureId, AgentRunKind.StepAgent, seeded.AgentId);
        Assert.Equal(HttpStatusCode.OK, (await Acknowledge(retry, item)).StatusCode);
    }

    [Fact]
    public async Task StaleRevisionAndClosedRunRejected()
    {
        var (seeded, runId, spec) = await Arrange();
        await _reader.TextAsync(spec["url"]!.GetValue<string>());

        var stale = await Acknowledge(runId, (spec["id"]!.GetValue<string>(), "ffffffffffffffff"));
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        Assert.Contains("retrieve_first", await stale.Content.ReadAsStringAsync());

        _factory.WithDb(db => { var r = db.AgentRuns.Single(x => x.Id == runId); r.Reported = true; return db.SaveChanges(); });
        Assert.Equal(HttpStatusCode.Conflict, (await Acknowledge(runId, (spec["id"]!.GetValue<string>(), spec["revision"]!.GetValue<string>()))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Acknowledge(Guid.NewGuid(), ("x", "y"))).StatusCode);
    }

    [Fact]
    public async Task MalformedItemsRejectedAsBadRequest()
    {
        var (_, runId, spec) = await Arrange();
        await _reader.TextAsync(spec["url"]!.GetValue<string>());
        var id = spec["id"]!.GetValue<string>();
        var revision = spec["revision"]!.GetValue<string>();

        var response = await _client.PostAsJsonAsync($"/api/runs/{runId}/acknowledge", new
        {
            items = new object[] { new { resourceId = id, revision }, new { resourceId = (string?)null, revision }, new { resourceId = id } },
        });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var body = JsonNode.Parse(await response.Content.ReadAsStringAsync())!;
        Assert.Single(body["acknowledged"]!.AsArray());
        var rejected = body["rejected"]!.AsArray();
        Assert.Equal(2, rejected.Count);
        Assert.All(rejected, r => Assert.Equal("bad_request", r!["code"]!.GetValue<string>()));
    }
}
