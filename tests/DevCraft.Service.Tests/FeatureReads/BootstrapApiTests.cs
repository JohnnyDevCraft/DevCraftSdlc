using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using DevCraft.Core.Domain;
using DevCraft.Core.FeatureReads;

namespace DevCraft.Service.Tests.FeatureReads;

[Collection("Service")]
public sealed class BootstrapApiTests : IClassFixture<ServiceFactory>
{
    private readonly ServiceFactory _factory;

    public BootstrapApiTests(ServiceFactory factory)
    {
        _factory = factory;
        _factory.CreateClient().Dispose();
    }

    private async Task<JsonObject> Bootstrap(Guid featureId, Guid? runId = null)
    {
        var response = await _factory.Authorized().GetAsync(FeatureReadRoutes.Bootstrap(featureId, runId));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return JsonNode.Parse(await ReadAssert.WithinBudget(response))!.AsObject();
    }

    private static List<JsonObject> Manifest(JsonObject bootstrap) => bootstrap["manifest"]!.AsArray().Select(m => m!.AsObject()).ToList();

    private static JsonObject Field(JsonObject bootstrap, string name) =>
        bootstrap["workItem"]!["fields"]!.AsArray().Select(f => f!.AsObject()).Single(f => f["name"]!.GetValue<string>() == name);

    [Fact]
    public async Task TheBootstrapReturnsTheEssentials()
    {
        var seed = BootstrapSeed.Create(_factory);

        var bootstrap = await Bootstrap(seed.FeatureId);

        Assert.Equal(seed.FeatureId, bootstrap["feature"]!["id"]!.GetValue<Guid>());
        Assert.False(string.IsNullOrEmpty(bootstrap["workItem"]!["titleId"]!.GetValue<string>()));
        Assert.Equal(seed.ProjectId, bootstrap["project"]!["id"]!.GetValue<Guid>());
        Assert.Equal(1, bootstrap["logSummary"]!["count"]!.GetValue<int>());
        Assert.Single(bootstrap["logs"]!["items"]!.AsArray());
        Assert.NotEmpty(Manifest(bootstrap));
        Assert.Equal(FeatureReadRoutes.Handoff(seed.FeatureId), bootstrap["handoff"]!["path"]!.GetValue<string>());
    }

    [Fact]
    public async Task TheBootstrapShowsTheCurrentRun()
    {
        var seed = BootstrapSeed.Create(_factory);
        var runId = seed.AddRun(_factory, AgentRunKind.StepAgent);

        var run = (await Bootstrap(seed.FeatureId))["run"]!;

        Assert.Equal(runId, run["id"]!.GetValue<Guid>());
        Assert.Equal("StepAgent", run["kind"]!.GetValue<string>());
        Assert.Equal("Implementation", run["status"]!.GetValue<string>());
        Assert.NotNull(run["startedAt"]);
    }

    [Fact]
    public async Task WithoutAnActiveRunTheRunIsNull()
    {
        var seed = BootstrapSeed.Create(_factory);
        seed.AddRun(_factory, AgentRunKind.StepAgent, active: false);

        Assert.Null((await Bootstrap(seed.FeatureId))["run"]);
    }

    [Fact]
    public async Task HugeWorkItemTextAndDocsAreListedNotInlined()
    {
        var huge = new string('d', 300_000);
        var seed = BootstrapSeed.Create(_factory, dossier: huge, docContent: new string('c', 100_000), docCount: 5);
        FeatureSeed.Comments(_factory, seed.FeatureId, 40, _ => new string('l', 2_000));

        var bootstrap = await Bootstrap(seed.FeatureId);

        var dossier = Field(bootstrap, "dossier");
        Assert.Null(dossier["content"]);
        Assert.Equal(300_000, dossier["contentLength"]!.GetValue<int>());
        Assert.Equal(FeatureReadRoutes.Resource(seed.FeatureId, "workitem", "dossier"), dossier["path"]!.GetValue<string>());
        Assert.All(Manifest(bootstrap).Where(m => m["kind"]!.GetValue<string>() == "doc"), m => Assert.Equal(100_000, m["contentLength"]!.GetValue<int>()));
        Assert.DoesNotContain(new string('c', 1_000), bootstrap.ToJsonString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task SmallWorkItemTextIsInlined()
    {
        var seed = BootstrapSeed.Create(_factory);

        var bootstrap = await Bootstrap(seed.FeatureId);

        Assert.Equal("# Small dossier", Field(bootstrap, "dossier")["content"]!.GetValue<string>());
        Assert.Equal("Short description.", Field(bootstrap, "description")["content"]!.GetValue<string>());
    }

    [Fact]
    public async Task TheManifestListsEveryResourceTheContextDelivers()
    {
        var seed = BootstrapSeed.Create(_factory);
        var context = (await _factory.Authorized().GetFromJsonAsync<JsonObject>($"/api/features/{seed.FeatureId}/context"))!;

        var manifest = Manifest(await Bootstrap(seed.FeatureId));

        HashSet<string> Names(string kind) => manifest.Where(m => m["kind"]!.GetValue<string>() == kind).Select(m => m["name"]!.GetValue<string>()).ToHashSet();
        HashSet<string> ContextNames(string key) => context[key]!.AsArray().Select(x => x!["name"]!.GetValue<string>()).ToHashSet();
        Assert.Equal(context["docs"]!.AsArray().Select(d => d!["type"]!.GetValue<string>()).ToHashSet(), Names("doc"));
        Assert.Equal(ContextNames("standards"), Names("standard"));
        Assert.Equal(ContextNames("architectures"), Names("architecture"));
        Assert.Equal(ContextNames("governance"), Names("governance"));
        Assert.Equal(ContextNames("skills"), Names("skill"));
        Assert.Equal(manifest.Count(m => m["kind"]!.GetValue<string>() == "governance"), Names("governance").Count);
    }

    [Fact]
    public async Task EveryManifestPathIsRetrievable()
    {
        var seed = BootstrapSeed.Create(_factory);
        var client = _factory.Authorized();

        foreach (var entry in Manifest(await Bootstrap(seed.FeatureId)))
        {
            var resource = (await client.GetFromJsonAsync<JsonObject>(entry["path"]!.GetValue<string>()))!;
            Assert.Equal(entry["contentLength"]!.GetValue<int>(), resource["totalLength"]!.GetValue<int>());
        }
    }

    [Fact]
    public async Task AnOversizedDocRebuildsExactlyFromChunks()
    {
        const string unit = "Doc 😀 line\r\n\"q\" \\b\\ \u0001 <x> é\n🚀";
        var content = string.Concat(Enumerable.Repeat(unit, 3_000));
        var seed = BootstrapSeed.Create(_factory, docContent: content, docCount: 1);

        var (text, chunks) = await ChunkReader.ReadAll(_factory.Authorized(), FeatureReadRoutes.Resource(seed.FeatureId, "doc", seed.SpecDocId.ToString()));

        Assert.True(chunks.Count > 1);
        Assert.Equal(content, text, StringComparer.Ordinal);
        Assert.Equal(Encoding.UTF8.GetBytes(content), Encoding.UTF8.GetBytes(text));
    }

    [Fact]
    public async Task AWorkItemFieldIsReadableByName()
    {
        var seed = BootstrapSeed.Create(_factory, dossier: "# The dossier");

        var resource = (await _factory.Authorized().GetFromJsonAsync<JsonObject>(FeatureReadRoutes.Resource(seed.FeatureId, "workitem", "dossier")))!;

        Assert.Equal("# The dossier", resource["content"]!.GetValue<string>());
    }

    [Fact]
    public async Task AProjectFieldIsReadableByName()
    {
        var seed = BootstrapSeed.Create(_factory);

        var resource = (await _factory.Authorized().GetFromJsonAsync<JsonObject>(FeatureReadRoutes.Resource(seed.FeatureId, "project", "architecture")))!;

        Assert.Equal("# Arch", resource["content"]!.GetValue<string>());
    }

    [Fact]
    public async Task ADocOfAnotherFeatureLooksExactlyLikeAnUnknownOne()
    {
        var seed = BootstrapSeed.Create(_factory);
        var other = BootstrapSeed.Create(_factory);
        var client = _factory.Authorized();

        var foreign = await client.GetAsync(FeatureReadRoutes.Resource(seed.FeatureId, "doc", other.SpecDocId.ToString()));
        var unknown = await client.GetAsync(FeatureReadRoutes.Resource(seed.FeatureId, "doc", Guid.NewGuid().ToString()));

        Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
        Assert.Equal(await unknown.Content.ReadAsStringAsync(), await foreign.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task ALibraryItemNotLinkedToTheProjectOrAgentIsNotFound()
    {
        var seed = BootstrapSeed.Create(_factory);
        var client = _factory.Authorized();

        var unlinked = await client.GetAsync(FeatureReadRoutes.Resource(seed.FeatureId, "standard", seed.UnlinkedStandardId.ToString()));
        var unknown = await client.GetAsync(FeatureReadRoutes.Resource(seed.FeatureId, "standard", Guid.NewGuid().ToString()));

        Assert.Equal(HttpStatusCode.NotFound, unlinked.StatusCode);
        Assert.Equal(await unknown.Content.ReadAsStringAsync(), await unlinked.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task AReviewAgentSkillIsNotServedWithoutTheReviewRun()
    {
        var seed = BootstrapSeed.Create(_factory);

        var response = await _factory.Authorized().GetAsync(FeatureReadRoutes.Resource(seed.FeatureId, "skill", seed.ReviewSkillId.ToString()));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task AnUnknownResourceKindIsRejected()
    {
        var seed = BootstrapSeed.Create(_factory);

        var response = await _factory.Authorized().GetAsync(FeatureReadRoutes.Resource(seed.FeatureId, "secrets", "x"));

        Assert.Equal("invalid_request", await ReadAssert.Error(response, HttpStatusCode.BadRequest));
    }

    [Fact]
    public async Task AReviewRunSeesItsOwnSkillsAndGovernance()
    {
        var seed = BootstrapSeed.Create(_factory);
        var runId = seed.AddRun(_factory, AgentRunKind.Review, review: true);
        var client = _factory.Authorized();

        var manifest = Manifest(await Bootstrap(seed.FeatureId, runId));

        var skill = manifest.Single(m => m["kind"]!.GetValue<string>() == "skill");
        Assert.Equal(seed.ReviewSkillId.ToString(), skill["id"]!.GetValue<string>());
        Assert.Contains(manifest, m => m["id"]!.GetValue<string>() == seed.ReviewGovernanceId.ToString());
        Assert.All(manifest, m => Assert.EndsWith($"?runId={runId}", m["path"]!.GetValue<string>(), StringComparison.Ordinal));
        var resource = (await client.GetFromJsonAsync<JsonObject>(skill["path"]!.GetValue<string>()))!;
        Assert.Equal("Review carefully.", resource["content"]!.GetValue<string>());
    }

    [Fact]
    public async Task ARunOfAnotherFeatureIsNotFound()
    {
        var seed = BootstrapSeed.Create(_factory);
        var other = BootstrapSeed.Create(_factory);
        var runId = other.AddRun(_factory, AgentRunKind.StepAgent);

        var response = await _factory.Authorized().GetAsync(FeatureReadRoutes.Bootstrap(seed.FeatureId, runId));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task UnknownFeatureIsNotFound()
    {
        var response = await _factory.Authorized().GetAsync(FeatureReadRoutes.Bootstrap(Guid.NewGuid()));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
