using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using DevCraft.Core.Domain;
using DevCraft.Core.Retrieval;
using DevCraft.Service.Tests.Fixtures;

namespace DevCraft.Service.Tests.Retrieval;

[Collection("Service")]
public class ResourceRetrievalTests : IClassFixture<ServiceFactory>
{
    private readonly ServiceFactory _factory;
    private readonly HttpClient _client;
    private readonly ManifestReader _reader;

    public ResourceRetrievalTests(ServiceFactory factory)
    {
        _factory = factory;
        _client = factory.Authorized();
        _reader = new ManifestReader(_client);
    }

    private static string Big()
    {
        var builder = new StringBuilder();
        while (builder.Length < 210_000)
        {
            builder.Append("Résumé 中文 😀 \"q\" \\ \n");
        }

        return builder.ToString();
    }

    public static TheoryData<string> Kinds() => ["featureDocument", "dossier", "workItemDescription", "projectDocument", "standard", "architecture", "governance", "skill"];

    [Theory]
    [MemberData(nameof(Kinds))]
    public async Task EachResourceTypeChunkedLosslessly(string kind)
    {
        var text = Big();
        var seeded = ManifestSeed.Full(_factory);
        var resourceId = _factory.WithDb(db =>
        {
            var feature = db.Features.Single(f => f.Id == seeded.FeatureId);
            string id;
            switch (kind)
            {
                case "featureDocument":
                    var doc = db.FeatureDocs.First(d => d.FeatureId == feature.Id);
                    doc.Contents = text;
                    id = doc.Id.ToString();
                    break;
                case "dossier":
                    db.WorkItems.Single(w => w.Id == seeded.WorkItemId).Dossier = text;
                    id = $"workitem:{seeded.WorkItemId}:dossier";
                    break;
                case "workItemDescription":
                    db.WorkItems.Single(w => w.Id == seeded.WorkItemId).Description = text;
                    id = $"workitem:{seeded.WorkItemId}:description";
                    break;
                case "projectDocument":
                    db.Projects.Single(p => p.Id == seeded.ProjectId).Discovery = text;
                    id = $"project:{seeded.ProjectId}:discovery";
                    break;
                case "standard":
                    var standard = db.ProjectStandards.Where(l => l.ProjectId == seeded.ProjectId).Select(l => l.Standard).First();
                    standard.Content = text;
                    id = standard.Id.ToString();
                    break;
                case "architecture":
                    var architecture = db.ProjectArchitectures.Where(l => l.ProjectId == seeded.ProjectId).Select(l => l.Architecture).First();
                    architecture.Content = text;
                    id = architecture.Id.ToString();
                    break;
                case "governance":
                    var governance = db.ProjectGovernance.Where(l => l.ProjectId == seeded.ProjectId).Select(l => l.Governance).First();
                    governance.Content = text;
                    id = governance.Id.ToString();
                    break;
                default:
                    var skill = db.AgentSkills.Where(s => s.AgentId == seeded.AgentId).Select(s => s.Skill).First();
                    skill.Content = text;
                    id = skill.Id.ToString();
                    break;
            }

            db.SaveChanges();
            return id;
        });

        var rebuilt = await _reader.TextAsync($"/api/features/{seeded.FeatureId}/resources/{Uri.EscapeDataString(resourceId)}");

        Assert.Equal(text, rebuilt);
    }

    [Fact]
    public async Task ResourceReadAndAcknowledgeDoNotLoadLogBodies()
    {
        var featureId = RetrievalSeed.Feature(_factory);
        RetrievalSeed.Logs(_factory, featureId, RetrievalSeed.Comment(new string('b', 10_000)), RetrievalSeed.Comment(new string('c', 10_000)));
        var (docId, runId) = _factory.WithDb(db =>
        {
            var doc = new FeatureDoc { FeatureId = featureId, Type = FileType.Spec, Contents = "# Spec" };
            var run = new AgentRun { Kind = AgentRunKind.StepAgent, FeatureId = featureId, Status = FeatureStatus.Implementation, Iteration = 1 };
            db.FeatureDocs.Add(doc);
            db.AgentRuns.Add(run);
            db.SaveChanges();
            return (doc.Id.ToString(), run.Id);
        });
        var commands = new List<string>();
        CommandCapture.Commands = commands;
        HttpResponseMessage read, acknowledge;
        try
        {
            read = await _client.GetAsync($"/api/features/{featureId}/resources/{docId}?runId={runId}");
            var revision = JsonNode.Parse(await read.Content.ReadAsStringAsync())!["revision"]!.GetValue<string>();
            acknowledge = await _client.PostAsJsonAsync($"/api/runs/{runId}/acknowledge", new { items = new[] { new { resourceId = docId, revision } } });
        }
        finally
        {
            CommandCapture.Commands = null;
        }

        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        Assert.Equal(HttpStatusCode.OK, acknowledge.StatusCode);
        Assert.All(commands.Where(c => c.Contains("FROM \"FeatureLogs\"", StringComparison.Ordinal)),
            c => Assert.DoesNotContain(".\"Content\"", c, StringComparison.Ordinal));
    }

    [Fact]
    public async Task ForeignResourceIdRejected()
    {
        var seeded = ManifestSeed.Full(_factory);
        var other = ManifestSeed.Full(_factory);
        var (otherDoc, unlinked) = _factory.WithDb(db =>
        {
            var standard = new Standard { Name = "Unlinked " + Guid.NewGuid(), Content = "not linked" };
            db.Standards.Add(standard);
            db.SaveChanges();
            return (db.FeatureDocs.First(d => d.FeatureId == other.FeatureId).Id, standard.Id);
        });

        foreach (var id in new[] { otherDoc.ToString(), $"project:{other.ProjectId}:architecture", $"workitem:{other.WorkItemId}:dossier", unlinked.ToString(), "nonsense" })
        {
            var response = await _client.GetAsync($"/api/features/{seeded.FeatureId}/resources/{Uri.EscapeDataString(id)}");
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        }
    }

    [Fact]
    public async Task StaleRevisionReturns409()
    {
        var seeded = ManifestSeed.Full(_factory);
        await _client.PutAsJsonAsync($"/api/features/{seeded.FeatureId}/docs/Spec", new { contents = new string('a', 120_000) });
        var docId = _factory.WithDb(db => db.FeatureDocs.Single(d => d.FeatureId == seeded.FeatureId && d.Type == FileType.Spec).Id);
        var first = await _reader.GetAsync($"/api/features/{seeded.FeatureId}/resources/{docId}");
        await _client.PutAsJsonAsync($"/api/features/{seeded.FeatureId}/docs/Spec", new { contents = new string('b', 120_000) });

        var stale = await _reader.GetAsync(first["next"]!.GetValue<string>(), HttpStatusCode.Conflict);

        Assert.Equal($"/api/features/{seeded.FeatureId}/resources/{docId}", stale["reread"]!.GetValue<string>());
    }

    [Fact]
    public async Task PutReturnsIdLengthRevisionNotContents()
    {
        var seeded = ManifestSeed.Full(_factory);
        var contents = new string('z', 150_000);

        var response = await _client.PutAsJsonAsync($"/api/features/{seeded.FeatureId}/docs/Research", new { contents });

        var body = await response.Content.ReadAsStringAsync();
        Assert.True(body.Length < 500, body);
        var json = JsonNode.Parse(body)!;
        Assert.Equal(150_000, json["contentLength"]!.GetValue<int>());
        Assert.Equal(ContentRevision.Of(contents), json["revision"]!.GetValue<string>());
        Assert.Equal("Research", json["type"]!.GetValue<string>());
        Assert.NotEqual(Guid.Empty, json["id"]!.GetValue<Guid>());
    }
}
