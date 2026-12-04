using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using DevCraft.Core.Domain;
using DevCraft.Core.Situation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace DevCraft.Service.Tests;

/// <summary>
/// Characterization of the rollup contract (R7.6) for every level of both scales. Runs start through
/// <c>POST /api/situation/summarize</c> with a recording launcher; success is driven by <c>POST /api/runs/{id}/summary</c>
/// and failure by <c>POST /api/runs/{id}/fail</c> (AN-23).
/// </summary>
[Collection("Service")]
public class RollupContractTests : IClassFixture<RecordingLauncherServiceFactory>
{
    private const string Recorder = "Rollup Recorder";
    private readonly RecordingLauncherServiceFactory _factory;
    private readonly HttpClient _client;

    public RollupContractTests(RecordingLauncherServiceFactory factory)
    {
        _factory = factory;
        _factory.CreateClient().Dispose();
        _client = _factory.Authorized();
        Reset();
    }

    public static TheoryData<string, SummaryType> Levels => new()
    {
        { "weeks", SummaryType.Weekly },
        { "weeks", SummaryType.Month },
        { "weeks", SummaryType.Quarterly },
        { "weeks", SummaryType.Annually },
        { "sprint", SummaryType.Sprint },
        { "sprint", SummaryType.Quarterly },
        { "sprint", SummaryType.Annually },
    };

    private static readonly DateTime[] SpreadDates =
    [
        new(2019, 3, 1, 9, 0, 0, DateTimeKind.Utc),
        new(2024, 7, 15, 9, 0, 0, DateTimeKind.Utc),
        new(2026, 11, 30, 9, 0, 0, DateTimeKind.Utc),
    ];

    [Theory]
    [MemberData(nameof(Levels))]
    public async Task TakesAllEligibleUnlinkedOfLevelBelowRegardlessOfDate(string scale, SummaryType level)
    {
        UseScale(scale);
        var eligible = SpreadDates.Select(d => SeedSource(scale, level, d)).ToList();
        var linked = SeedSource(scale, level, SpreadDates[0], linked: true);
        var legacy = SeedSource(scale, level, SpreadDates[1], legacy: true);
        var otherLevel = SeedSummary(level, SpreadDates[2]); // the level itself is never its own source

        var (status, body) = await Summarize(level);

        Assert.Equal(HttpStatusCode.Accepted, status);
        Assert.Equal(3, body["sources"]!.GetValue<int>());
        var prompt = await File.ReadAllTextAsync(_factory.Launcher.Launches.Single().PromptFile);
        Assert.All(eligible, id => Assert.Contains(id.ToString(), prompt));
        Assert.DoesNotContain(linked.ToString(), prompt);
        Assert.DoesNotContain(legacy.ToString(), prompt);
        Assert.DoesNotContain(otherLevel.ToString(), prompt);
    }

    [Theory]
    [MemberData(nameof(Levels))]
    public async Task NoAutomaticCascade(string scale, SummaryType level)
    {
        UseScale(scale);
        SeedSource(scale, level, SpreadDates[0]);
        var runId = await StartRun(level);

        var callback = await _client.PostAsJsonAsync($"/api/runs/{runId}/summary", new { contents = "rolled up" });

        Assert.Equal(HttpStatusCode.OK, callback.StatusCode);
        Assert.Single(_factory.Launcher.Launches);
        Assert.Equal(1, _factory.WithDb(db => db.AgentRuns.Count(r => r.Kind == AgentRunKind.Summary)));
        var created = _factory.WithDb(db => db.LogSummaries.Single(s => s.Contents == "rolled up"));
        Assert.Equal(level, created.SummaryType);
        Assert.Null(created.SummaryId);
    }

    [Theory]
    [MemberData(nameof(Levels))]
    public async Task SuccessLinksSourcesAndSetsCoverage(string scale, SummaryType level)
    {
        UseScale(scale);
        var sources = SpreadDates.Select(d => SeedSource(scale, level, d)).ToList();
        var runId = await StartRun(level);

        var callback = await _client.PostAsJsonAsync($"/api/runs/{runId}/summary", new { contents = "covered" });
        var body = (await callback.Content.ReadFromJsonAsync<JsonObject>())!;

        Assert.Equal(HttpStatusCode.OK, callback.StatusCode);
        var summaryId = Guid.Parse(body["summaryId"]!.GetValue<string>());
        Assert.Equal(sources.Order(), Parents(scale, level, summaryId).Order());
        var created = _factory.WithDb(db => db.LogSummaries.Single(s => s.Id == summaryId));
        Assert.Equal(SpreadDates[0], created.CoveredFrom);
        Assert.Equal(SpreadDates[^1], created.CoveredTo);
        var run = _factory.WithDb(db => db.AgentRuns.Single(r => r.Id == runId));
        Assert.True(run.Reported);
        Assert.Equal(AgentRunOutcome.Completed, run.Outcome);
    }

    [Theory]
    [MemberData(nameof(Levels))]
    public async Task FailedRunChangesNothing(string scale, SummaryType level)
    {
        UseScale(scale);
        var source = SeedSource(scale, level, SpreadDates[0]);
        var before = SummaryCount(level);
        var runId = await StartRun(level);

        var failed = await _client.PostAsJsonAsync($"/api/runs/{runId}/fail", new { reason = "agent gave up" });

        Assert.Equal(HttpStatusCode.OK, failed.StatusCode);
        Assert.Equal(before, SummaryCount(level));
        Assert.Null(ParentOf(scale, level, source));
        Assert.Equal(AgentRunOutcome.Failed, _factory.WithDb(db => db.AgentRuns.Single(r => r.Id == runId).Outcome));
    }

    [Theory]
    [MemberData(nameof(Levels))]
    public async Task EmptyRunReturnsNothing(string scale, SummaryType level)
    {
        UseScale(scale);
        SeedSource(scale, level, SpreadDates[0], linked: true);

        var (status, body) = await Summarize(level);

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.True(body["nothing"]!.GetValue<bool>());
        Assert.Equal(level.ToString(), body["level"]!.GetValue<string>());
        Assert.Empty(_factory.Launcher.Launches);
        Assert.Equal(0, _factory.WithDb(db => db.AgentRuns.Count(r => r.Kind == AgentRunKind.Summary)));
    }

    [Theory]
    [MemberData(nameof(Levels))]
    public async Task RecordAddedDuringRunStaysEligible(string scale, SummaryType level)
    {
        UseScale(scale);
        SeedSource(scale, level, SpreadDates[0]);
        var runId = await StartRun(level);
        var late = SeedSource(scale, level, SpreadDates[1]);

        await _client.PostAsJsonAsync($"/api/runs/{runId}/summary", new { contents = "first" });
        CloseRuns(); // housekeeping closes a reported run; the loop is off in tests

        Assert.Null(ParentOf(scale, level, late));
        var (status, body) = await Summarize(level);
        Assert.Equal(HttpStatusCode.Accepted, status);
        Assert.Equal(1, body["sources"]!.GetValue<int>());
    }

    [Theory]
    [MemberData(nameof(Levels))]
    public async Task SecondRunSameLevelIs409(string scale, SummaryType level)
    {
        UseScale(scale);
        SeedSource(scale, level, SpreadDates[0]);
        await StartRun(level);

        var (status, body) = await Summarize(level);

        Assert.Equal(HttpStatusCode.Conflict, status);
        Assert.Contains("already running", body["error"]!.GetValue<string>());
        Assert.Single(_factory.Launcher.Launches);
    }

    [Theory]
    [MemberData(nameof(Levels))]
    public async Task SourcesKept(string scale, SummaryType level)
    {
        UseScale(scale);
        var sources = SpreadDates.Select(d => SeedSource(scale, level, d)).ToList();
        var runId = await StartRun(level);

        await _client.PostAsJsonAsync($"/api/runs/{runId}/summary", new { contents = "kept" });

        foreach (var id in sources)
        {
            Assert.Equal($"source {id}", ContentsOf(scale, level, id));
        }
    }

    private void UseScale(string scale)
    {
        var environment = _factory.Services.GetRequiredService<ServiceEnvironment>();
        environment.Config.Situation.Scale = scale;
        environment.Config.Situation.SummaryAgent = new DevCraft.Core.Configuration.BuiltInAgentSettings { System = Recorder, Model = "test-model" };
    }

    private async Task<(HttpStatusCode Status, JsonObject Body)> Summarize(SummaryType level)
    {
        var response = await _client.PostAsJsonAsync("/api/situation/summarize", new { level = level.ToString() });
        return (response.StatusCode, (await response.Content.ReadFromJsonAsync<JsonObject>())!);
    }

    private async Task<Guid> StartRun(SummaryType level)
    {
        var (status, body) = await Summarize(level);
        Assert.Equal(HttpStatusCode.Accepted, status);
        return Guid.Parse(body["runId"]!.GetValue<string>());
    }

    /// <summary>Seeds one record of the level below <paramref name="level"/>: a log entry, or a summary of the source level.</summary>
    private Guid SeedSource(string scale, SummaryType level, DateTime date, bool linked = false, bool legacy = false)
    {
        var source = SummaryLevels.SourceOf(level, scale);
        return _factory.WithDb(db =>
        {
            var parent = linked ? new LogSummary { SummaryType = level, Contents = "existing parent" } : null;
            Guid id;
            if (source is null)
            {
                var entry = new SALogEntry { LogDate = date, Summary = parent, LegacySummarized = legacy };
                entry.Contents = $"source {entry.Id}";
                db.SALogEntries.Add(entry);
                id = entry.Id;
            }
            else
            {
                var summary = new LogSummary { SummaryType = source.Value, DateCreated = date, CoveredFrom = date, CoveredTo = date, Summary = parent, LegacySummarized = legacy };
                summary.Contents = $"source {summary.Id}";
                db.LogSummaries.Add(summary);
                id = summary.Id;
            }

            db.SaveChanges();
            return id;
        });
    }

    private Guid SeedSummary(SummaryType type, DateTime date) => _factory.WithDb(db =>
    {
        var summary = new LogSummary { SummaryType = type, DateCreated = date, Contents = "same level" };
        db.LogSummaries.Add(summary);
        db.SaveChanges();
        return summary.Id;
    });

    private List<Guid> Parents(string scale, SummaryType level, Guid summaryId) => _factory.WithDb(db =>
        SummaryLevels.SourceOf(level, scale) is null
            ? db.SALogEntries.Where(e => e.SummaryId == summaryId).Select(e => e.Id).ToList()
            : db.LogSummaries.Where(s => s.SummaryId == summaryId).Select(s => s.Id).ToList());

    private Guid? ParentOf(string scale, SummaryType level, Guid id) => _factory.WithDb(db =>
        SummaryLevels.SourceOf(level, scale) is null
            ? db.SALogEntries.Single(e => e.Id == id).SummaryId
            : db.LogSummaries.Single(s => s.Id == id).SummaryId);

    private string ContentsOf(string scale, SummaryType level, Guid id) => _factory.WithDb(db =>
        SummaryLevels.SourceOf(level, scale) is null
            ? db.SALogEntries.Single(e => e.Id == id).Contents
            : db.LogSummaries.Single(s => s.Id == id).Contents);

    private int SummaryCount(SummaryType level) => _factory.WithDb(db => db.LogSummaries.Count(s => s.SummaryType == level));

    private void CloseRuns() => _factory.WithDb(db =>
        db.AgentRuns.Where(r => r.EndedAt == null).ExecuteUpdate(s => s.SetProperty(r => r.EndedAt, DateTime.UtcNow)));

    /// <summary>Every test starts from no situational records, no Summary runs, no open runs and an active recording agent system.</summary>
    private void Reset()
    {
        _factory.Launcher.Clear();
        CloseRuns();
        _factory.WithDb(db =>
        {
            db.AgentRuns.Where(r => r.Kind == AgentRunKind.Summary).ExecuteDelete();
            db.SALogEntries.ExecuteDelete();
            db.LogSummaries.ExecuteUpdate(s => s.SetProperty(x => x.SummaryId, (Guid?)null));
            db.LogSummaries.ExecuteDelete();
            if (!db.AgentSystems.Any(s => s.Name == Recorder))
            {
                db.AgentSystems.Add(new AgentSystem { Name = Recorder, Executable = "rollup-recorder", Arguments = "-p", ModelArg = "--model", Active = true });
                db.SaveChanges();
            }

            return 0;
        });
    }
}
