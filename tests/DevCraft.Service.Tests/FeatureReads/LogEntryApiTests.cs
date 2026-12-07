using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using DevCraft.Core.Automation;
using DevCraft.Core.Domain;
using DevCraft.Core.FeatureReads;
using DevCraft.Core.Workflow;

namespace DevCraft.Service.Tests.FeatureReads;

[Collection("Service")]
public sealed class LogEntryApiTests : IClassFixture<ServiceFactory>
{
    private readonly ServiceFactory _factory;

    public LogEntryApiTests(ServiceFactory factory)
    {
        _factory = factory;
        _factory.CreateClient().Dispose();
    }

    private static string Mixed(int length)
    {
        const string unit = "Line 😀 one\r\n\"quoted\" \\path\\ \u0001 <tag> & é\n🚀x";
        var builder = new StringBuilder(length + unit.Length);
        while (builder.Length < length)
        {
            builder.Append(unit);
        }

        return builder.ToString();
    }

    private Guid Entry(Guid featureId, string content, string? origin = null) =>
        FeatureSeed.Log(_factory, new FeatureLog { FeatureId = featureId, Type = LogType.Comment, Status = FeatureStatus.Approval, Content = content, LogDate = FeatureSeed.Base, Origin = origin });

    [Fact]
    public async Task ASmallEntryIsReturnedWhole()
    {
        var featureId = FeatureSeed.Feature(_factory);
        var logId = Entry(featureId, "Small review finding.");

        var entry = (await _factory.Authorized().GetFromJsonAsync<JsonObject>(FeatureReadRoutes.LogEntry(featureId, logId)))!;

        Assert.Equal("Small review finding.", entry["content"]!.GetValue<string>());
        Assert.False(entry["hasMore"]!.GetValue<bool>());
        Assert.Equal(21, entry["totalLength"]!.GetValue<int>());
        Assert.Equal(logId, entry["id"]!.GetValue<Guid>());
    }

    [Fact]
    public async Task AnEntryOverTwoHundredThousandUnitsRebuildsExactly()
    {
        var featureId = FeatureSeed.Feature(_factory);
        var content = Mixed(200_500);
        var logId = Entry(featureId, content);

        var (text, chunks) = await ChunkReader.ReadAll(_factory.Authorized(), FeatureReadRoutes.LogEntry(featureId, logId));

        Assert.True(chunks.Count > 1);
        Assert.Equal(content, text, StringComparer.Ordinal);
        Assert.Equal(Encoding.UTF8.GetBytes(content), Encoding.UTF8.GetBytes(text));
    }

    [Fact]
    public async Task AManagerEntryIsWrappedOnTheSingleRead()
    {
        var featureId = FeatureSeed.Feature(_factory);
        const string raw = "Please <<<fix>>> this.";
        var logId = Entry(featureId, raw, LogAuthor.ManagerOrigin);

        var entry = (await _factory.Authorized().GetFromJsonAsync<JsonObject>(FeatureReadRoutes.LogEntry(featureId, logId)))!;

        Assert.Equal(RemoteInstructionText.Wrap(raw), entry["content"]!.GetValue<string>());
        Assert.Equal("Manager", entry["origin"]!.GetValue<string>());
        Assert.True(entry["untrusted"]!.GetValue<bool>());
    }

    [Fact]
    public async Task EveryChunkOfAManagerEntryIsFlagged()
    {
        var featureId = FeatureSeed.Feature(_factory);
        var raw = Mixed(60_000);
        var logId = Entry(featureId, raw, LogAuthor.ManagerOrigin);

        var (text, chunks) = await ChunkReader.ReadAll(_factory.Authorized(), FeatureReadRoutes.LogEntry(featureId, logId));

        Assert.True(chunks.Count > 2);
        Assert.All(chunks, c => Assert.True(c["untrusted"]!.GetValue<bool>()));
        Assert.All(chunks, c => Assert.Equal("Manager", c["origin"]!.GetValue<string>()));
        Assert.Equal(RemoteInstructionText.Wrap(raw), text, StringComparer.Ordinal);
    }

    [Fact]
    public async Task ALogIdOfAnotherFeatureLooksExactlyLikeAnUnknownOne()
    {
        var featureId = FeatureSeed.Feature(_factory);
        var otherLog = Entry(FeatureSeed.Feature(_factory), "elsewhere");
        var client = _factory.Authorized();

        var foreign = await client.GetAsync(FeatureReadRoutes.LogEntry(featureId, otherLog));
        var unknown = await client.GetAsync(FeatureReadRoutes.LogEntry(featureId, Guid.NewGuid()));

        Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
        Assert.Equal(await unknown.Content.ReadAsStringAsync(), await foreign.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("offset=-1")]
    [InlineData("offset=999")]
    [InlineData("length=0")]
    [InlineData("offset=2")]
    [InlineData("offset=x")]
    public async Task ABadOffsetOrLengthIsRejected(string query)
    {
        var featureId = FeatureSeed.Feature(_factory);
        var logId = Entry(featureId, "a😀bcdef");

        var response = await _factory.Authorized().GetAsync(FeatureReadRoutes.LogEntry(featureId, logId) + "?" + query);

        Assert.Equal("invalid_request", await ReadAssert.Error(response, HttpStatusCode.BadRequest));
    }

    [Fact]
    public async Task AnEntryReadLoadsOneRow()
    {
        var featureId = FeatureSeed.Feature(_factory);
        FeatureSeed.Comments(_factory, featureId, 30);
        var logId = Entry(featureId, "the one");
        var capture = new CapturingDbFactory(_factory.DataFolder);
        var reads = new FeatureReadService(capture, _factory.Token, LogCursor.CreateRandom());

        var result = await reads.ReadLogEntryAsync(featureId, logId, null, null);

        Assert.Equal("the one", result.Value!.Content);
        var logSelects = capture.Commands.Where(c => c.Contains("\"FeatureLogs\"", StringComparison.Ordinal)).ToList();
        Assert.Single(logSelects);
        Assert.Contains("\"Id\" = @", logSelects[0], StringComparison.Ordinal);
        Assert.Contains("\"FeatureId\" = @", logSelects[0], StringComparison.Ordinal);
    }

    [Fact]
    public async Task ATokenInStoredContentNeverReachesAChunk()
    {
        var featureId = FeatureSeed.Feature(_factory);
        var token = _factory.Token;
        var half = token.Length / 2;
        // Find where a plain-ASCII first chunk ends, then place the token across that edge, so a read that chunked the raw
        // text would split it between two chunks.
        var probeId = Entry(featureId, new string('a', 100_000));
        var probe = (await _factory.Authorized().GetFromJsonAsync<JsonObject>(FeatureReadRoutes.LogEntry(featureId, probeId)))!;
        var edge = probe["length"]!.GetValue<int>();
        var content = new string('a', edge - half) + token + new string('b', 50_000) + token;
        var logId = Entry(featureId, content);

        var (text, chunks) = await ChunkReader.ReadAll(_factory.Authorized(), FeatureReadRoutes.LogEntry(featureId, logId));

        Assert.All(chunks, c => Assert.DoesNotContain(token, c["content"]!.GetValue<string>(), StringComparison.Ordinal));
        Assert.All(chunks, c => Assert.False(c["content"]!.GetValue<string>().EndsWith(token[..half], StringComparison.Ordinal)));
        Assert.All(chunks, c => Assert.False(c["content"]!.GetValue<string>().StartsWith(token[half..], StringComparison.Ordinal)));
        var served = content.Replace(token, "[redacted]", StringComparison.Ordinal);
        Assert.Equal(served, text, StringComparer.Ordinal);
        Assert.Equal(served.Length, chunks[0]["totalLength"]!.GetValue<int>());
    }
}
