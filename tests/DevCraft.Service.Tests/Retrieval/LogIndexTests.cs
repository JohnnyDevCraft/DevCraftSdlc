using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using DevCraft.Core.Domain;
using DevCraft.Core.Retrieval;
using DevCraft.Service.Tests.Fixtures;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace DevCraft.Service.Tests.Retrieval;

[Collection("Service")]
public class LogIndexTests : IClassFixture<ServiceFactory>
{
    private readonly ServiceFactory _factory;
    private readonly HttpClient _client;

    public LogIndexTests(ServiceFactory factory)
    {
        _factory = factory;
        _client = factory.Authorized();
    }

    private async Task<JsonObject> Page(string url)
    {
        var response = await _client.GetAsync(url);
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, text);
        Assert.True(ResponseBudget.Fits(text), $"page is {ResponseBudget.McpSize(text)} bytes inside MCP");
        return JsonNode.Parse(text)!.AsObject();
    }

    private async Task<List<JsonObject>> All(string url)
    {
        var items = new List<JsonObject>();
        string? next = url;
        while (next is not null)
        {
            var page = await Page(next);
            Assert.True(page["items"]!.AsArray().Count <= ResponseBudget.MaxPageItems);
            items.AddRange(page["items"]!.AsArray().Select(i => i!.AsObject()));
            next = page["next"]?.GetValue<string>();
        }

        return items;
    }

    [Fact]
    public async Task NewestFirstWithStableTieBreak()
    {
        var featureId = RetrievalSeed.Feature(_factory);
        var ids = RetrievalSeed.Logs(_factory, featureId, RetrievalSeed.Comment("one"), RetrievalSeed.Comment("two"), RetrievalSeed.Comment("three"));

        var page = await Page($"/api/features/{featureId}/logs");

        Assert.Equal([ids[2], ids[1], ids[0]], page["items"]!.AsArray().Select(i => i!["id"]!.GetValue<Guid>()));
        Assert.Equal(3, page["total"]!.GetValue<int>());
        Assert.Equal(0, page["remaining"]!.GetValue<int>());
        Assert.Null(page["next"]);
        var first = page["items"]![0]!;
        Assert.Equal($"/api/features/{featureId}/logs/{ids[2]}", first["url"]!.GetValue<string>());
        Assert.Equal("three", first["preview"]!.GetValue<string>());
        Assert.Equal(5, first["contentLength"]!.GetValue<int>());
        Assert.Equal(1, first["iteration"]!.GetValue<int>());
        Assert.False(first["resolved"]!.GetValue<bool>());
        Assert.Equal("Operator", first["author"]!.GetValue<string>());

        var ascending = await Page($"/api/features/{featureId}/logs?order=asc");
        Assert.Equal(ids, ascending["items"]!.AsArray().Select(i => i!["id"]!.GetValue<Guid>()));
    }

    [Fact]
    public async Task PagesWithinBudgetAndItemLimit()
    {
        var featureId = RetrievalSeed.Feature(_factory);
        RetrievalSeed.Bulk(_factory, featureId, 3_000, i => $"entry {i} " + Guid.NewGuid() + Guid.NewGuid());

        var first = await Page($"/api/features/{featureId}/logs");
        var all = await All($"/api/features/{featureId}/logs");

        Assert.Equal(3_000, first["total"]!.GetValue<int>());
        Assert.Equal(3_000 - first["items"]!.AsArray().Count, first["remaining"]!.GetValue<int>());
        Assert.Equal(3_000, all.Count);
        Assert.Equal(3_000, all.Select(i => i["id"]!.GetValue<Guid>()).Distinct().Count());
    }

    [Fact]
    public async Task SnapshotPagingDuringAppendsHasNoDuplicatesOrOmissions()
    {
        var featureId = RetrievalSeed.Feature(_factory);
        RetrievalSeed.Bulk(_factory, featureId, 230, i => $"entry {i}");
        var expected = _factory.WithDb(db => db.FeatureLogs.Where(l => l.FeatureId == featureId).Select(l => l.Id).ToList());

        var seen = new List<Guid>();
        string? next = $"/api/features/{featureId}/logs?limit=40";
        var appended = new List<Guid>();
        while (next is not null)
        {
            var page = await Page(next);
            seen.AddRange(page["items"]!.AsArray().Select(i => i!["id"]!.GetValue<Guid>()));
            next = page["next"]?.GetValue<string>();
            appended.AddRange(RetrievalSeed.Logs(_factory, featureId, RetrievalSeed.Comment("appended while paging")));
        }

        Assert.Equal(expected.Order(), seen.Order());
        Assert.Empty(seen.Intersect(appended));
        var fresh = await Page($"/api/features/{featureId}/logs?limit=5");
        Assert.Contains(fresh["items"]!.AsArray(), i => appended.Contains(i!["id"]!.GetValue<Guid>()));
    }

    public static TheoryData<string, string> Filters() => new()
    {
        { "iteration=2", "iter2" },
        { "type=Block", "blocked" },
        { "status=Approval", "review" },
        { "author=Manager", "remote" },
        { "contains=needle", "has needle" },
        { "from=2026-03-01T08:03:30Z&to=2026-03-01T08:04:30Z", "iter2" },
        { "resolution=resolved", "done" },
    };

    [Theory]
    [MemberData(nameof(Filters))]
    public async Task FiltersApply(string query, string expectedContent)
    {
        var featureId = RetrievalSeed.Feature(_factory);
        RetrievalSeed.Logs(_factory, featureId,
            new FeatureLog { Type = LogType.Comment, Status = FeatureStatus.Implementation, Content = "has needle", Iteration = 1, LogDate = RetrievalSeed.T0.AddMinutes(1) },
            new FeatureLog { Type = LogType.Block, Status = FeatureStatus.Implementation, Content = "blocked", Iteration = 1, LogDate = RetrievalSeed.T0.AddMinutes(2) },
            new FeatureLog { Type = LogType.Comment, Status = FeatureStatus.Approval, Content = "review", Iteration = 1, LogDate = RetrievalSeed.T0.AddMinutes(3) },
            new FeatureLog { Type = LogType.Comment, Status = FeatureStatus.Implementation, Content = "iter2", Iteration = 2, LogDate = RetrievalSeed.T0.AddMinutes(4) },
            new FeatureLog { Type = LogType.Comment, Status = FeatureStatus.Implementation, Content = "remote", Iteration = 1, Origin = "Manager", LogDate = RetrievalSeed.T0.AddMinutes(5) },
            new FeatureLog { Type = LogType.Comment, Status = FeatureStatus.Implementation, Content = "done", Iteration = 1, LogDate = RetrievalSeed.T0.AddMinutes(6), ResolvedAt = RetrievalSeed.T0.AddMinutes(7), ResolvedBy = "Operator", ResolutionNote = "fixed" });

        var items = await All($"/api/features/{featureId}/logs?{query}");

        var item = Assert.Single(items);
        Assert.Contains(expectedContent, item["preview"]!.GetValue<string>());
    }

    [Fact]
    public async Task UnresolvedFilterExcludesResolved()
    {
        var featureId = RetrievalSeed.Feature(_factory);
        RetrievalSeed.Logs(_factory, featureId, RetrievalSeed.Comment("open"),
            new FeatureLog { Type = LogType.Comment, Status = FeatureStatus.Implementation, Content = "closed", ResolvedAt = RetrievalSeed.T0, ResolvedBy = "Operator", ResolutionNote = "x" });

        var items = await All($"/api/features/{featureId}/logs?resolution=unresolved");

        Assert.Equal("open", Assert.Single(items)["preview"]!.GetValue<string>());
    }

    [Fact]
    public async Task IndexDoesNotLoadBodies()
    {
        var featureId = RetrievalSeed.Feature(_factory);
        RetrievalSeed.Logs(_factory, featureId, RetrievalSeed.Comment(new string('b', 10_000)));
        var commands = new List<string>();
        CommandCapture.Commands = commands;
        try
        {
            await Page($"/api/features/{featureId}/logs");
        }
        finally
        {
            CommandCapture.Commands = null;
        }

        var selects = commands.Where(c => c.Contains("FROM \"FeatureLogs\"", StringComparison.Ordinal)).ToList();
        Assert.NotEmpty(selects);
        Assert.All(selects, c => Assert.DoesNotMatch(@"(SELECT|,)\s*""f""\.""Content""\s*(,|FROM)", c));
        Assert.Contains(selects, c => c.Contains("substr", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task PreviewAtMost200CharsNoLoneSurrogate()
    {
        var featureId = RetrievalSeed.Feature(_factory);
        var text = new string('a', 199) + "😀" + new string('z', 500);
        RetrievalSeed.Logs(_factory, featureId, RetrievalSeed.Comment(text));

        var preview = (await Page($"/api/features/{featureId}/logs"))["items"]![0]!["preview"]!.GetValue<string>();

        Assert.True(preview.Length <= ResponseBudget.PreviewChars);
        Assert.False(char.IsHighSurrogate(preview[^1]));
        Assert.Equal(new string('a', 199), preview);
    }

    [Fact]
    public async Task MalformedOrForeignCursorRejected()
    {
        var featureId = RetrievalSeed.Feature(_factory);
        var otherId = RetrievalSeed.Feature(_factory);
        RetrievalSeed.Bulk(_factory, otherId, 60, i => $"x{i}");
        var otherNext = (await Page($"/api/features/{otherId}/logs?limit=10"))["next"]!.GetValue<string>();
        var cursor = otherNext[(otherNext.IndexOf("cursor=", StringComparison.Ordinal) + 7)..].Split('&')[0];

        var malformed = await _client.GetAsync($"/api/features/{featureId}/logs?cursor=not-a-cursor");
        var foreign = await _client.GetAsync($"/api/features/{featureId}/logs?cursor={cursor}");

        Assert.Equal(HttpStatusCode.BadRequest, malformed.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, foreign.StatusCode);
        var error = await foreign.Content.ReadFromJsonAsync<JsonObject>();
        Assert.Contains($"/api/features/{featureId}/logs", error!["reread"]!.GetValue<string>());
    }

    [Fact]
    public async Task AuthorizationUnchanged()
    {
        var featureId = RetrievalSeed.Feature(_factory);
        var logId = RetrievalSeed.Logs(_factory, featureId, RetrievalSeed.Comment("secret"))[0];
        var anonymous = _factory.CreateClient();
        var wrong = _factory.CreateClient();
        wrong.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", "wrong-token");

        foreach (var client in new[] { anonymous, wrong })
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync($"/api/features/{featureId}/logs")).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync($"/api/features/{featureId}/logs/{logId}")).StatusCode);
        }
    }
}

/// <summary>Collects the SQL the service runs while a test sets <see cref="Commands"/>.</summary>
public sealed class CommandCapture : DbCommandInterceptor
{
    public static List<string>? Commands { get; set; }

    public override InterceptionResult<System.Data.Common.DbDataReader> ReaderExecuting(System.Data.Common.DbCommand command, CommandEventData eventData, InterceptionResult<System.Data.Common.DbDataReader> result)
    {
        Commands?.Add(command.CommandText);
        return result;
    }

    public override ValueTask<InterceptionResult<System.Data.Common.DbDataReader>> ReaderExecutingAsync(System.Data.Common.DbCommand command, CommandEventData eventData, InterceptionResult<System.Data.Common.DbDataReader> result, CancellationToken cancellationToken = default)
    {
        Commands?.Add(command.CommandText);
        return ValueTask.FromResult(result);
    }
}
