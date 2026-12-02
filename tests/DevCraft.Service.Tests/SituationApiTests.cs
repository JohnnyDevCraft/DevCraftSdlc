using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using DevCraft.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Service.Tests;

[Collection("Service")]
public class SituationApiTests : IClassFixture<ServiceFactory>
{
    private readonly ServiceFactory _factory;

    public SituationApiTests(ServiceFactory factory)
    {
        _factory = factory;
        _factory.CreateClient().Dispose();
    }

    [Fact]
    public async Task CreateLogEntry_MissingContents_Returns400()
    {
        var response = await _factory.Authorized().PostAsJsonAsync("/api/sa-log", new { contents = "  ", contextType = "General" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task CreateLogEntry_KeepsGivenLogDate()
    {
        var marker = "dated-" + Guid.NewGuid().ToString("N")[..6];
        var response = await _factory.Authorized().PostAsJsonAsync("/api/sa-log", new { contents = marker, logDate = "2026-03-04T05:06:07Z", contextType = "Meeting" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var stored = _factory.WithDb(db => db.SALogEntries.Single(e => e.Contents == marker));
        Assert.Equal(new DateTime(2026, 3, 4, 5, 6, 7), stored.LogDate);
    }

    [Fact]
    public async Task GetLogEntries_ContainsAndDateRangeFilters()
    {
        var tag = Guid.NewGuid().ToString("N")[..8];
        _factory.WithDb(db =>
        {
            db.SALogEntries.AddRange(
                new SALogEntry { Contents = $"Outage review {tag}", LogDate = new DateTime(2025, 1, 10, 0, 0, 0, DateTimeKind.Utc) },
                new SALogEntry { Contents = $"outage follow-up {tag}", LogDate = new DateTime(2025, 2, 10, 0, 0, 0, DateTimeKind.Utc) },
                new SALogEntry { Contents = $"Lunch {tag}", LogDate = new DateTime(2025, 1, 12, 0, 0, 0, DateTimeKind.Utc) });
            return db.SaveChanges();
        });
        var client = _factory.Authorized();

        var contains = await client.GetFromJsonAsync<JsonArray>($"/api/sa-log?contains=REVIEW%20{tag}");
        var ranged = await client.GetFromJsonAsync<JsonArray>($"/api/sa-log?contains={tag}&from=2025-01-01&to=2025-01-31");

        Assert.Single(contains!);
        Assert.Equal(2, ranged!.Count);
    }

    [Fact]
    public async Task GetLogEntries_NoParams_Unchanged_AndBadDate_Returns400()
    {
        var client = _factory.Authorized();

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/sa-log")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/sa-log?from=soon")).StatusCode);
    }

    [Fact]
    public async Task GetSummaries_ContainsAndRangeFilter()
    {
        var tag = Guid.NewGuid().ToString("N")[..8];
        _factory.WithDb(db =>
        {
            db.LogSummaries.AddRange(
                new LogSummary { Contents = $"Week {tag}", SummaryType = SummaryType.Weekly, CoveredFrom = new DateTime(2024, 5, 6), CoveredTo = new DateTime(2024, 5, 10) },
                new LogSummary { Contents = $"Later week {tag}", SummaryType = SummaryType.Weekly, CoveredFrom = new DateTime(2024, 7, 1), CoveredTo = new DateTime(2024, 7, 5) });
            return db.SaveChanges();
        });

        var found = await _factory.Authorized().GetFromJsonAsync<JsonArray>($"/api/summaries?contains={tag}&from=2024-05-08&to=2024-05-31");

        Assert.Equal($"Week {tag}", Assert.Single(found!)!["contents"]!.GetValue<string>());
    }

    [Fact]
    public async Task Summarize_InvalidLevel_Returns400()
    {
        var response = await _factory.Authorized().PostAsJsonAsync("/api/situation/summarize", new { level = "Fortnightly" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task SummaryCallback_UnknownRun_Returns409()
    {
        var response = await _factory.Authorized().PostAsJsonAsync($"/api/runs/{Guid.NewGuid()}/summary", new { contents = "x" });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task SummaryCallback_CreatesSummaryForOpenRun()
    {
        var (runId, entryId) = _factory.WithDb(db =>
        {
            var entry = new SALogEntry { Contents = "cb-" + Guid.NewGuid().ToString("N")[..6], LogDate = new DateTime(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc) };
            db.SALogEntries.Add(entry);
            var run = new AgentRun
            {
                Kind = AgentRunKind.Summary,
                Payload = new DevCraft.Core.Situation.SummaryRunPayload(SummaryType.Weekly, "weeks", true, [entry.Id]).ToJson(),
            };
            db.AgentRuns.Add(run);
            db.SaveChanges();
            return (run.Id, entry.Id);
        });

        var response = await _factory.Authorized().PostAsJsonAsync($"/api/runs/{runId}/summary", new { contents = "# Weekly" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonObject>();
        Assert.Equal(entryId.ToString(), body!["linked"]!.AsArray().Single()!.GetValue<string>());
        Assert.NotNull(_factory.WithDb(db => db.SALogEntries.Single(e => e.Id == entryId).SummaryId));
    }

    [Fact]
    public async Task GetLogEntries_SummaryIdFilter_ListsSources()
    {
        var summaryId = _factory.WithDb(db =>
        {
            var summary = new LogSummary { Contents = "parent", SummaryType = SummaryType.Weekly };
            db.LogSummaries.Add(summary);
            db.SALogEntries.Add(new SALogEntry { Contents = "child", Summary = summary });
            db.SALogEntries.Add(new SALogEntry { Contents = "other" });
            db.SaveChanges();
            return summary.Id;
        });
        var client = _factory.Authorized();

        var children = await client.GetFromJsonAsync<JsonArray>($"/api/sa-log?summaryId={summaryId}");

        Assert.Equal("child", Assert.Single(children!)!["contents"]!.GetValue<string>());
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/summaries?summaryId=nope")).StatusCode);
    }
}
