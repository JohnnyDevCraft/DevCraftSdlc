using System.Net;
using System.Text.Json.Nodes;
using DevCraft.Core.Domain;
using DevCraft.Service.Tests.Fixtures;

namespace DevCraft.Service.Tests.Retrieval;

/// <summary>WI-132 TEST-160, TEST-161, TEST-170: what a run reads is recorded, and only for its own open run.</summary>
[Collection("Service")]
public class RetrievalTrackingTests : IClassFixture<ServiceFactory>
{
    private readonly ServiceFactory _factory;
    private readonly ManifestReader _reader;

    public RetrievalTrackingTests(ServiceFactory factory)
    {
        _factory = factory;
        _reader = new ManifestReader(factory.Authorized());
    }

    private static IEnumerable<string> Urls(JsonNode node) => node switch
    {
        JsonObject o => o.SelectMany(p => p.Key is "url" or "next" or "self" or "logIndex" && p.Value is JsonValue v && v.TryGetValue<string>(out var s) ? [s] : p.Value is null ? [] : Urls(p.Value)),
        JsonArray a => a.Where(i => i is not null).SelectMany(i => Urls(i!)),
        _ => [],
    };

    [Fact]
    public async Task ManifestWithRunIdMarksRunAndTagsUrls()
    {
        var seeded = ManifestSeed.Full(_factory);
        RetrievalSeed.Bulk(_factory, seeded.FeatureId, 300, i => $"finding {i} " + Guid.NewGuid() + Guid.NewGuid());
        var runId = ManifestSeed.Run(_factory, seeded.FeatureId, AgentRunKind.StepAgent, seeded.AgentId);

        var manifest = await _reader.GetAsync($"/api/features/{seeded.FeatureId}/context?runId={runId}");

        Assert.NotNull(_factory.WithDb(db => db.AgentRuns.Single(r => r.Id == runId).ManifestRequestedAt));
        Assert.Equal(runId, manifest["runId"]!.GetValue<Guid>());
        Assert.Equal($"/api/runs/{runId}/acknowledge", manifest["links"]!["acknowledge"]!.GetValue<string>());
        var urls = Urls(manifest).ToList();
        Assert.NotEmpty(urls);
        Assert.All(urls, u => Assert.Contains($"runId={runId}", u));
    }

    [Fact]
    public async Task FinalChunkRecordsRetrievedNotAcknowledged()
    {
        var seeded = ManifestSeed.Full(_factory);
        var docId = _factory.WithDb(db =>
        {
            var doc = db.FeatureDocs.First(d => d.FeatureId == seeded.FeatureId);
            doc.Contents = new string('x', 120_000);
            db.SaveChanges();
            return doc.Id;
        });
        var runId = ManifestSeed.Run(_factory, seeded.FeatureId, AgentRunKind.StepAgent, seeded.AgentId);
        var url = $"/api/features/{seeded.FeatureId}/resources/{docId}?runId={runId}";

        var first = await _reader.GetAsync(url);
        Assert.False(first["complete"]!.GetValue<bool>());
        Assert.Empty(_factory.WithDb(db => db.RunResources.Where(r => r.RunId == runId).ToList()));

        await _reader.TextAsync(url);

        var row = Assert.Single(_factory.WithDb(db => db.RunResources.Where(r => r.RunId == runId).ToList()));
        Assert.Equal(docId.ToString(), row.ResourceId);
        Assert.NotNull(row.RetrievedAt);
        Assert.Null(row.AcknowledgedAt);
    }

    [Fact]
    public async Task ForeignOrClosedRunIdRejectedAndNothingRecorded()
    {
        var seeded = ManifestSeed.Full(_factory);
        var other = ManifestSeed.Full(_factory);
        var foreign = ManifestSeed.Run(_factory, other.FeatureId, AgentRunKind.StepAgent, other.AgentId);
        var closed = ManifestSeed.Run(_factory, seeded.FeatureId, AgentRunKind.StepAgent, seeded.AgentId);
        _factory.WithDb(db => { var r = db.AgentRuns.Single(x => x.Id == closed); r.EndedAt = DateTime.UtcNow; r.Reported = true; return db.SaveChanges(); });
        var docId = _factory.WithDb(db => db.FeatureDocs.First(d => d.FeatureId == seeded.FeatureId).Id);
        var logId = RetrievalSeed.Logs(_factory, seeded.FeatureId, RetrievalSeed.Comment("note"))[0];

        foreach (var (runId, status) in new[] { (foreign, HttpStatusCode.NotFound), (closed, HttpStatusCode.Conflict), (Guid.NewGuid(), HttpStatusCode.NotFound) })
        {
            foreach (var path in new[] { "context", $"resources/{docId}", $"logs/{logId}", "logs" })
            {
                var error = await _reader.GetAsync($"/api/features/{seeded.FeatureId}/{path}?runId={runId}", status);
                Assert.True(error.ToJsonString().Length < 5_000);
            }
        }

        Assert.Empty(_factory.WithDb(db => db.RunResources.Where(r => r.RunId == foreign || r.RunId == closed).ToList()));
        Assert.Null(_factory.WithDb(db => db.AgentRuns.Single(r => r.Id == foreign).ManifestRequestedAt));
        Assert.Null(_factory.WithDb(db => db.AgentRuns.Single(r => r.Id == closed).ManifestRequestedAt));
    }
}
