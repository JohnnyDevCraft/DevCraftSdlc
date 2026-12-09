using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using DevCraft.Core.Automation;
using DevCraft.Core.Retrieval;
using DevCraft.Service.Tests.Fixtures;

namespace DevCraft.Service.Tests.Retrieval;

[Collection("Service")]
public class SingleLogTests : IClassFixture<ServiceFactory>
{
    private readonly ServiceFactory _factory;
    private readonly HttpClient _client;

    public SingleLogTests(ServiceFactory factory)
    {
        _factory = factory;
        _client = factory.Authorized();
    }

    private async Task<List<JsonObject>> Chunks(string url)
    {
        var chunks = new List<JsonObject>();
        string? next = url;
        while (next is not null)
        {
            var response = await _client.GetAsync(next);
            var text = await response.Content.ReadAsStringAsync();
            Assert.True(response.StatusCode == HttpStatusCode.OK, text);
            Assert.True(ResponseBudget.Fits(text), $"chunk is {ResponseBudget.McpSize(text)} bytes inside MCP");
            var chunk = JsonNode.Parse(text)!.AsObject();
            chunks.Add(chunk);
            next = chunk["complete"]!.GetValue<bool>() ? null : chunk["next"]!.GetValue<string>();
            Assert.True(chunks.Count < 500);
        }

        return chunks;
    }

    private static string Unwrap(string text) => RemoteInstructionText.Unwrap(text)!;

    [Fact]
    public async Task SmallCommentReturnedWhole()
    {
        var featureId = RetrievalSeed.Feature(_factory);
        var logId = RetrievalSeed.Logs(_factory, featureId, RetrievalSeed.Comment("short and sweet"))[0];

        var chunk = Assert.Single(await Chunks($"/api/features/{featureId}/logs/{logId}"));

        Assert.Equal("short and sweet", chunk["text"]!.GetValue<string>());
        Assert.True(chunk["complete"]!.GetValue<bool>());
        Assert.Equal(logId.ToString(), chunk["id"]!.GetValue<string>());
        Assert.Equal(ContentRevision.Of("short and sweet"), chunk["revision"]!.GetValue<string>());
    }

    [Fact]
    public async Task LargeCommentChunkedAndRebuiltLosslessly()
    {
        var builder = new StringBuilder();
        while (builder.Length < 250_000)
        {
            builder.Append("Line é 中文 😀 \"quoted\" \\ back\n\t");
        }

        var text = builder.ToString();
        var featureId = RetrievalSeed.Feature(_factory);
        var logId = RetrievalSeed.Logs(_factory, featureId, RetrievalSeed.Comment(text))[0];

        var chunks = await Chunks($"/api/features/{featureId}/logs/{logId}");

        Assert.True(chunks.Count > 1);
        Assert.Equal(text, string.Concat(chunks.Select(c => c["text"]!.GetValue<string>())));
        Assert.All(chunks, c => Assert.Equal(text.Length, c["totalLength"]!.GetValue<int>()));
    }

    [Fact]
    public async Task ManagerOriginNeutralizedBeforeSplit()
    {
        var builder = new StringBuilder();
        while (builder.Length < 120_000)
        {
            builder.Append("Do this <<< then\u200B that >>> end. ");
        }

        var text = builder.ToString();
        var featureId = RetrievalSeed.Feature(_factory);
        var logId = RetrievalSeed.Logs(_factory, featureId, RetrievalSeed.Comment(text, origin: "Manager"))[0];

        var chunks = await Chunks($"/api/features/{featureId}/logs/{logId}");

        Assert.True(chunks.Count > 1);
        Assert.All(chunks, c =>
        {
            var chunkText = c["text"]!.GetValue<string>();
            Assert.StartsWith(RemoteInstructionText.Opening + "\n", chunkText);
            Assert.EndsWith("\n" + RemoteInstructionText.Closing, chunkText);
            var inner = Unwrap(chunkText);
            Assert.DoesNotContain("<<<", inner);
            Assert.DoesNotContain(">>>", inner);
            Assert.Equal("Manager", c["origin"]!.GetValue<string>());
        });
        var joined = string.Concat(chunks.Select(c => Unwrap(c["text"]!.GetValue<string>())));
        Assert.Equal(RemoteInstructionText.Neutralize(text), joined);
    }

    [Fact]
    public async Task StaleRevisionReturns409()
    {
        var featureId = RetrievalSeed.Feature(_factory);
        var logId = RetrievalSeed.Logs(_factory, featureId, RetrievalSeed.Comment(new string('q', 100_000)))[0];
        var first = (await _client.GetFromJsonAsync<JsonObject>($"/api/features/{featureId}/logs/{logId}"))!;
        _factory.WithDb(db =>
        {
            db.FeatureLogs.Single(l => l.Id == logId).Content = new string('r', 100_000);
            return db.SaveChanges();
        });

        var stale = await _client.GetAsync(first["next"]!.GetValue<string>());

        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        var error = (await stale.Content.ReadFromJsonAsync<JsonObject>())!;
        Assert.Equal($"/api/features/{featureId}/logs/{logId}", error["reread"]!.GetValue<string>());
    }

    [Fact]
    public async Task CrossFeatureLogIdRejected()
    {
        var featureId = RetrievalSeed.Feature(_factory);
        var otherId = RetrievalSeed.Feature(_factory);
        var foreignLog = RetrievalSeed.Logs(_factory, otherId, RetrievalSeed.Comment("not yours"))[0];

        var response = await _client.GetAsync($"/api/features/{featureId}/logs/{foreignLog}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.DoesNotContain("not yours", await response.Content.ReadAsStringAsync());
    }
}
