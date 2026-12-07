using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using DevCraft.Core.Domain;
using DevCraft.Core.FeatureReads;
using DevCraft.Core.Workflow;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Service.Tests.FeatureReads;

[Collection("Service")]
public sealed class LogIndexApiTests : IClassFixture<ServiceFactory>
{
    private readonly ServiceFactory _factory;

    public LogIndexApiTests(ServiceFactory factory)
    {
        _factory = factory;
        _factory.CreateClient().Dispose();
    }

    private async Task<JsonObject> Page(string path) => (await _factory.Authorized().GetFromJsonAsync<JsonObject>(path))!;

    private static List<Guid> Ids(JsonObject page) => page["items"]!.AsArray().Select(i => i!["id"]!.GetValue<Guid>()).ToList();

    /// <summary>Every ID from the first page on, following nextCursor.</summary>
    private async Task<List<Guid>> Traverse(Guid featureId, string query = "", Func<Task>? afterFirstPage = null)
    {
        var ids = new List<Guid>();
        var path = FeatureReadRoutes.Logs(featureId) + "?" + query;
        var first = true;
        while (true)
        {
            var page = await Page(path);
            ids.AddRange(Ids(page));
            if (first && afterFirstPage is not null)
            {
                await afterFirstPage();
            }

            first = false;
            if (!page["hasMore"]!.GetValue<bool>())
            {
                return ids;
            }

            path = FeatureReadRoutes.Logs(featureId) + "?" + query + "&cursor=" + Uri.EscapeDataString(page["nextCursor"]!.GetValue<string>());
        }
    }

    [Fact]
    public async Task TheNewestEntryComesFirst()
    {
        var featureId = FeatureSeed.Feature(_factory);
        var ids = FeatureSeed.Comments(_factory, featureId, 5);

        var page = await Page(FeatureReadRoutes.Logs(featureId));

        Assert.Equal(ids[^1], Ids(page)[0]);
    }

    [Fact]
    public async Task EqualDatesAreOrderedTheSameWayEveryTime()
    {
        var featureId = FeatureSeed.Feature(_factory);
        FeatureSeed.Comments(_factory, featureId, 12, start: FeatureSeed.Base);
        var updated = _factory.WithDb(db => db.Database.ExecuteSqlRaw($"UPDATE FeatureLogs SET LogDate = '2026-03-01 12:00:00' WHERE FeatureId = '{featureId.ToString().ToUpperInvariant()}'"));
        Assert.Equal(12, updated);

        var first = await Traverse(featureId, "limit=5");
        var second = await Traverse(featureId, "limit=5");

        Assert.Equal(12, first.Distinct().Count());
        Assert.Equal(first, second);
    }

    [Fact]
    public async Task NullDatesAreReturnedLastWhenNewestFirst()
    {
        var featureId = FeatureSeed.Feature(_factory);
        var dated = FeatureSeed.Comments(_factory, featureId, 4);
        var undated = Enumerable.Range(0, 3).Select(i => FeatureSeed.Log(_factory, new FeatureLog { FeatureId = featureId, Type = LogType.Comment, Status = FeatureStatus.Implementation, Content = "undated", LogDate = null })).ToList();

        var ids = await Traverse(featureId, "limit=2");

        Assert.Equal(7, ids.Count);
        Assert.Equal(undated.OrderBy(i => i).ToHashSet(), ids.TakeLast(3).ToHashSet());
        Assert.Equal(dated.AsEnumerable().Reverse(), ids.Take(4));
    }

    [Fact]
    public async Task NullDatesAreReturnedFirstWhenOldestFirst()
    {
        var featureId = FeatureSeed.Feature(_factory);
        var dated = FeatureSeed.Comments(_factory, featureId, 4);
        var undated = Enumerable.Range(0, 3).Select(i => FeatureSeed.Log(_factory, new FeatureLog { FeatureId = featureId, Type = LogType.Comment, Status = FeatureStatus.Implementation, Content = "undated", LogDate = null })).ToList();

        var ids = await Traverse(featureId, "limit=2&order=asc");

        Assert.Equal(7, ids.Count);
        Assert.Equal(undated.ToHashSet(), ids.Take(3).ToHashSet());
        Assert.Equal(dated, ids.Skip(3));
    }

    [Fact]
    public async Task EntriesAppendedDuringATraversalCauseNoGapsOrDuplicates()
    {
        var featureId = FeatureSeed.Feature(_factory);
        var original = FeatureSeed.Comments(_factory, featureId, 9);

        var ids = await Traverse(featureId, "limit=3", () =>
        {
            FeatureSeed.Comments(_factory, featureId, 3, start: FeatureSeed.Base.AddDays(1));
            return Task.CompletedTask;
        });

        Assert.Equal(original.Count, ids.Count);
        Assert.Equal(original.ToHashSet(), ids.ToHashSet());
    }

    [Fact]
    public async Task AFullPageOfWorstCasePreviewsStaysWithinTheBudget()
    {
        var featureId = FeatureSeed.Feature(_factory);
        var worst = string.Concat(Enumerable.Repeat("😀\u0001", 200));
        var all = FeatureSeed.Comments(_factory, featureId, 50, _ => worst);

        var response = await _factory.Authorized().GetAsync(FeatureReadRoutes.Logs(featureId) + "?limit=50");
        var page = JsonNode.Parse(await ReadAssert.WithinBudget(response))!.AsObject();

        Assert.True(page["hasMore"]!.GetValue<bool>());
        Assert.Equal(all.ToHashSet(), (await Traverse(featureId, "limit=50")).ToHashSet());
    }

    [Fact]
    public async Task ItemsCarryALengthAndPreviewButNoContent()
    {
        var featureId = FeatureSeed.Feature(_factory);
        FeatureSeed.Comments(_factory, featureId, 1, _ => new string('x', 10_000));

        var item = (await Page(FeatureReadRoutes.Logs(featureId)))["items"]![0]!.AsObject();

        Assert.Null(item["content"]);
        Assert.Equal(10_000, item["contentLength"]!.GetValue<int>());
        Assert.Equal(LogPreview.MaxLength, item["preview"]!.GetValue<string>().Length);
    }

    [Fact]
    public async Task AManagerEntryPreviewIsWrapped()
    {
        var featureId = FeatureSeed.Feature(_factory);
        const string raw = "remote <<<do this>>> ​now";
        FeatureSeed.Log(_factory, new FeatureLog { FeatureId = featureId, Type = LogType.Comment, Status = FeatureStatus.Approval, Content = raw, LogDate = FeatureSeed.Base, Origin = LogAuthor.ManagerOrigin });

        var item = (await Page(FeatureReadRoutes.Logs(featureId)))["items"]![0]!.AsObject();

        Assert.StartsWith(DevCraft.Core.Automation.RemoteInstructionText.Opening, item["preview"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Equal(DevCraft.Core.Automation.RemoteInstructionText.Wrap(raw).Length, item["contentLength"]!.GetValue<int>());
        Assert.Equal(LogAuthor.Manager.DisplayName, item["author"]!.GetValue<string>());
        Assert.True(item["untrusted"]!.GetValue<bool>());
    }

    [Fact]
    public async Task UnknownFeatureIsNotFound()
    {
        var response = await _factory.Authorized().GetAsync(FeatureReadRoutes.Logs(Guid.NewGuid()));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Theory]
    [InlineData("limit=0")]
    [InlineData("limit=51")]
    [InlineData("limit=abc")]
    [InlineData("type=Nonsense")]
    [InlineData("status=Nonsense")]
    [InlineData("author=robot")]
    [InlineData("order=sideways")]
    [InlineData("after=not-a-date")]
    public async Task ABadQueryValueIsRejected(string query)
    {
        var featureId = FeatureSeed.Feature(_factory);

        var response = await _factory.Authorized().GetAsync(FeatureReadRoutes.Logs(featureId) + "?" + query);

        Assert.Equal("invalid_request", await ReadAssert.Error(response, HttpStatusCode.BadRequest));
    }

    [Fact]
    public async Task ABoundFromAnotherFeatureIsRejected()
    {
        var featureId = FeatureSeed.Feature(_factory);
        var other = FeatureSeed.Comments(_factory, FeatureSeed.Feature(_factory), 1)[0];

        var response = await _factory.Authorized().GetAsync(FeatureReadRoutes.Logs(featureId) + "?after=" + other);

        Assert.Equal("invalid_request", await ReadAssert.Error(response, HttpStatusCode.BadRequest));
    }

    [Fact]
    public async Task ACursorFromAnotherFeatureIsInvalid()
    {
        var featureA = FeatureSeed.Feature(_factory);
        var featureB = FeatureSeed.Feature(_factory);
        FeatureSeed.Comments(_factory, featureA, 3);
        var cursor = (await Page(FeatureReadRoutes.Logs(featureA) + "?limit=1"))["nextCursor"]!.GetValue<string>();

        var response = await _factory.Authorized().GetAsync(FeatureReadRoutes.Logs(featureB) + "?cursor=" + Uri.EscapeDataString(cursor));

        Assert.Equal("invalid_cursor", await ReadAssert.Error(response, HttpStatusCode.BadRequest));
    }

    [Theory]
    [InlineData("order=asc")]
    [InlineData("type=Comment")]
    [InlineData("author=operator")]
    public async Task ACursorReusedWithAnotherFilterIsInvalid(string query)
    {
        var featureId = FeatureSeed.Feature(_factory);
        FeatureSeed.Comments(_factory, featureId, 3);
        var cursor = (await Page(FeatureReadRoutes.Logs(featureId) + "?limit=1"))["nextCursor"]!.GetValue<string>();

        var response = await _factory.Authorized().GetAsync(FeatureReadRoutes.Logs(featureId) + "?" + query + "&cursor=" + Uri.EscapeDataString(cursor));

        Assert.Equal("invalid_cursor", await ReadAssert.Error(response, HttpStatusCode.BadRequest));
    }

    [Theory]
    [InlineData("garbage")]
    [InlineData("")]
    [InlineData("tamper")]
    public async Task ATamperedOrGarbageCursorIsInvalid(string kind)
    {
        var featureId = FeatureSeed.Feature(_factory);
        FeatureSeed.Comments(_factory, featureId, 3, i => $"secret-content-{i}");
        var cursor = (await Page(FeatureReadRoutes.Logs(featureId) + "?limit=1"))["nextCursor"]!.GetValue<string>();
        var bad = kind switch
        {
            "garbage" => "not-a-cursor!",
            "" => "e30.AAAA",
            _ => (cursor[0] == 'A' ? 'B' : 'A') + cursor[1..],
        };

        var response = await _factory.Authorized().GetAsync(FeatureReadRoutes.Logs(featureId) + "?cursor=" + Uri.EscapeDataString(bad));
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("invalid_cursor", body, StringComparison.Ordinal);
        Assert.DoesNotContain("secret-content", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ACursorSignedByAnotherKeyHasExpired()
    {
        var featureId = FeatureSeed.Feature(_factory);
        var ids = FeatureSeed.Comments(_factory, featureId, 3, i => $"secret-content-{i}");
        var previousProcess = LogCursor.CreateRandom();
        var cursor = previousProcess.Issue(featureId, LogIndexRequest.Default.FilterHash(), FeatureSeed.Base.AddMinutes(2), ids[2]);

        var response = await _factory.Authorized().GetAsync(FeatureReadRoutes.Logs(featureId) + "?cursor=" + Uri.EscapeDataString(cursor));
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("cursor_expired", body, StringComparison.Ordinal);
        Assert.DoesNotContain("secret-content", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheSummaryReportsCountAndNewestEntry()
    {
        var featureId = FeatureSeed.Feature(_factory);
        var ids = FeatureSeed.Comments(_factory, featureId, 4);

        var summary = await Page(FeatureReadRoutes.LogSummary(featureId));

        Assert.Equal(4, summary["count"]!.GetValue<int>());
        Assert.Equal(ids[^1], summary["newestLogId"]!.GetValue<Guid>());
    }

    [Fact]
    public async Task TheSummaryChangesWhenAnEntryIsAppended()
    {
        var featureId = FeatureSeed.Feature(_factory);
        FeatureSeed.Comments(_factory, featureId, 2);
        var newer = FeatureSeed.Comments(_factory, featureId, 1, start: FeatureSeed.Base.AddDays(1))[0];

        var summary = await Page(FeatureReadRoutes.LogSummary(featureId));

        Assert.Equal(3, summary["count"]!.GetValue<int>());
        Assert.Equal(newer, summary["newestLogId"]!.GetValue<Guid>());
    }
}
