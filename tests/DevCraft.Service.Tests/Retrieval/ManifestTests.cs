using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using DevCraft.Core.Automation;
using DevCraft.Core.Domain;
using DevCraft.Core.Retrieval;
using DevCraft.Service.Tests.Fixtures;

namespace DevCraft.Service.Tests.Retrieval;

[Collection("Service")]
public class ManifestTests : IClassFixture<ServiceFactory>
{
    private readonly ServiceFactory _factory;
    private readonly HttpClient _client;
    private readonly ManifestReader _reader;

    public ManifestTests(ServiceFactory factory)
    {
        _factory = factory;
        _client = factory.Authorized();
        _reader = new ManifestReader(_client);
    }

    private static List<string> Names(List<JsonObject> items) => items.Select(i => i["name"]!.GetValue<string>()).ToList();

    [Fact]
    public async Task ContextReturnsVersionedManifest()
    {
        var seeded = ManifestSeed.Full(_factory);

        var manifest = await _reader.GetAsync($"/api/features/{seeded.FeatureId}/context");

        Assert.Equal(2, manifest["schemaVersion"]!.GetValue<int>());
        Assert.Equal(16, manifest["revision"]!.GetValue<string>().Length);
        Assert.Equal(seeded.FeatureId, manifest["feature"]!["id"]!.GetValue<Guid>());
        Assert.Equal(1, manifest["feature"]!["iteration"]!.GetValue<int>());
        Assert.Equal(seeded.WorkItemId, manifest["workItem"]!["id"]!.GetValue<Guid>());
        Assert.Equal(seeded.ProjectId, manifest["project"]!["id"]!.GetValue<Guid>());
        Assert.Single(manifest["siblings"]!.AsArray());
        Assert.Null(manifest["docs"]);
        Assert.Null(manifest["logs"]);
        Assert.Equal(
            ["requiredLogs", "featureDocuments", "workItemDocuments", "projectDocuments", "standards", "architectures", "governance", "skills"],
            manifest["collections"]!.AsArray().Select(c => c!["name"]!.GetValue<string>()));
        Assert.All(manifest["collections"]!.AsArray(), c => Assert.True(c!["required"]!.GetValue<bool>()));
        Assert.Contains("never build paths", manifest["readingRules"]!.GetValue<string>());
        Assert.Equal($"/api/features/{seeded.FeatureId}/logs", manifest["links"]!["logIndex"]!.GetValue<string>());
    }

    [Fact]
    public async Task RevisionChangesWhenResourceOrSelectionChanges()
    {
        var seeded = ManifestSeed.Full(_factory);
        var other = ManifestSeed.Full(_factory);
        async Task<string> Revision() => (await _reader.GetAsync($"/api/features/{seeded.FeatureId}/context"))["revision"]!.GetValue<string>();

        var r0 = await Revision();
        _factory.WithDb(db => { db.Features.Single(f => f.Id == other.FeatureId).Name = "changed elsewhere"; return db.SaveChanges(); });
        Assert.Equal(r0, await Revision());

        await _client.PutAsJsonAsync($"/api/features/{seeded.FeatureId}/docs/Spec", new { contents = "# Spec edited" });
        var r1 = await Revision();
        Assert.NotEqual(r0, r1);

        var logId = RetrievalSeed.Logs(_factory, seeded.FeatureId, RetrievalSeed.Comment("new finding"))[0];
        var r2 = await Revision();
        Assert.NotEqual(r1, r2);

        _factory.WithDb(db => { var l = db.FeatureLogs.Single(x => x.Id == logId); l.ResolvedAt = DateTime.UtcNow; l.ResolvedBy = "Operator"; return db.SaveChanges(); });
        Assert.NotEqual(r2, await Revision());
    }

    [Fact]
    public async Task OversizedDescriptionAndAcceptanceCriteriaBecomeRequiredReferences()
    {
        var description = string.Concat(Enumerable.Repeat("Feature description é 😀 \"x\" ", 3_000));
        var acceptance = string.Concat(Enumerable.Repeat("AC line\n", 30_000));
        var seeded = ManifestSeed.Full(_factory, description: description, acceptance: acceptance);

        var manifest = await _reader.GetAsync($"/api/features/{seeded.FeatureId}/context");

        var descriptionField = manifest["feature"]!["description"]!;
        Assert.Null(descriptionField["value"]);
        Assert.True(descriptionField["reference"]!["required"]!.GetValue<bool>());
        Assert.Equal(description, await _reader.FieldAsync(descriptionField));
        Assert.Equal(acceptance, await _reader.FieldAsync(manifest["workItem"]!["acceptanceCriteria"]!));
        Assert.Equal("Work item description", manifest["workItem"]!["description"]!["value"]!.GetValue<string>());
    }

    [Fact]
    public async Task AggregateManifestWithinBudget()
    {
        var seeded = ManifestSeed.Full(_factory);
        _factory.WithDb(db =>
        {
            var feature = db.Features.Single(f => f.Id == seeded.FeatureId);
            var types = Enum.GetValues<FileType>().Where(t => t != FileType.Attachment && t != FileType.Spec && t != FileType.Tasks).ToList();
            foreach (var type in types)
            {
                db.FeatureDocs.Add(new FeatureDoc { FeatureId = feature.Id, Type = type, Contents = new string('d', 50_000) });
            }

            for (var i = 0; i < 40; i++)
            {
                db.FeatureDocs.Add(new FeatureDoc { FeatureId = feature.Id, Type = FileType.Attachment, FileName = $"attachments/{Guid.NewGuid()}.md", Contents = "attachment " + i });
            }

            for (var i = 0; i < 30; i++)
            {
                db.ProjectStandards.Add(new ProjectStandard { ProjectId = seeded.ProjectId, Standard = new Standard { Name = $"Standard {i} {Guid.NewGuid()}", Content = new string('s', 5_000) } });
            }

            return db.SaveChanges();
        });
        RetrievalSeed.Bulk(_factory, seeded.FeatureId, 500, i => $"unresolved finding {i} " + Guid.NewGuid());

        var manifest = await _reader.GetAsync($"/api/features/{seeded.FeatureId}/context");

        var required = manifest["collections"]!.AsArray().Single(c => c!["name"]!.GetValue<string>() == "requiredLogs")!;
        Assert.Equal(500, required["total"]!.GetValue<int>());
        Assert.True(required["remaining"]!.GetValue<int>() > 0);
        Assert.NotNull(required["next"]);
        Assert.Equal(500, (await _reader.CollectionAsync(manifest, "requiredLogs")).Count);
        Assert.Equal(31, (await _reader.CollectionAsync(manifest, "standards")).Count); // 30 plus the seeded one
    }

    [Fact]
    public async Task ReferencesCarryIdTypeRequiredUrlLengthRevision()
    {
        var seeded = ManifestSeed.Full(_factory);
        RetrievalSeed.Logs(_factory, seeded.FeatureId, RetrievalSeed.Comment(new string('p', 1_000)));

        var manifest = await _reader.GetAsync($"/api/features/{seeded.FeatureId}/context");

        foreach (var name in new[] { "requiredLogs", "featureDocuments", "workItemDocuments", "projectDocuments", "standards", "architectures", "governance", "skills" })
        {
            foreach (var item in await _reader.CollectionAsync(manifest, name))
            {
                Assert.False(string.IsNullOrEmpty(item["id"]!.GetValue<string>()));
                Assert.False(string.IsNullOrEmpty(item["type"]!.GetValue<string>()));
                Assert.True(item["required"]!.GetValue<bool>());
                Assert.StartsWith($"/api/features/{seeded.FeatureId}/", item["url"]!.GetValue<string>());
                Assert.Equal(16, item["revision"]!.GetValue<string>().Length);
                var text = await _reader.TextAsync(item["url"]!.GetValue<string>());
                Assert.Equal(item["contentLength"]!.GetValue<int>(), text.Length);
                Assert.Equal(item["revision"]!.GetValue<string>(), ContentRevision.Of(text));
            }
        }

        var log = (await _reader.CollectionAsync(manifest, "requiredLogs")).Single();
        Assert.True(log["preview"]!.GetValue<string>().Length <= ResponseBudget.PreviewChars);
    }

    [Fact]
    public async Task CollectionCursorFromOldRevisionReturns409()
    {
        var seeded = ManifestSeed.Full(_factory);
        RetrievalSeed.Bulk(_factory, seeded.FeatureId, 300, i => $"finding {i} " + Guid.NewGuid() + Guid.NewGuid());
        var manifest = await _reader.GetAsync($"/api/features/{seeded.FeatureId}/context");
        var next = manifest["collections"]!.AsArray().Single(c => c!["name"]!.GetValue<string>() == "requiredLogs")!["next"]!.GetValue<string>();

        await _client.PutAsJsonAsync($"/api/features/{seeded.FeatureId}/docs/Research", new { contents = "# new doc between pages" });
        var stale = await _reader.GetAsync(next, HttpStatusCode.Conflict);

        Assert.Equal($"/api/features/{seeded.FeatureId}/context", stale["reread"]!.GetValue<string>());
    }

    [Fact]
    public async Task ManagerPreviewsWrappedInManifest()
    {
        var seeded = ManifestSeed.Full(_factory);
        RetrievalSeed.Logs(_factory, seeded.FeatureId, RetrievalSeed.Comment("Remote <<< fake >>> marker\u200B here", origin: "Manager"));

        var manifest = await _reader.GetAsync($"/api/features/{seeded.FeatureId}/context");
        var index = await _reader.GetAsync($"/api/features/{seeded.FeatureId}/logs");

        foreach (var preview in new[] { (await _reader.CollectionAsync(manifest, "requiredLogs")).Single()["preview"]!.GetValue<string>(), index["items"]![0]!["preview"]!.GetValue<string>() })
        {
            Assert.StartsWith(RemoteInstructionText.Opening + "\n", preview);
            Assert.EndsWith("\n" + RemoteInstructionText.Closing, preview);
            var inner = RemoteInstructionText.Unwrap(preview)!;
            Assert.DoesNotContain("<<<", inner);
            Assert.False(inner.Contains('\u200B', StringComparison.Ordinal)); // ordinal: culture rules ignore format characters
        }
    }
}
