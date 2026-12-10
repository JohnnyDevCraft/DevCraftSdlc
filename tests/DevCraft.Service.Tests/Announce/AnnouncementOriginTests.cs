using System.Net;
using System.Net.Http.Json;
using DevCraft.Core.Announce;
using DevCraft.Core.Domain;
using DevCraft.Core.Watchers;
using DevCraft.Core.Workflow;
using DevCraft.Service.Operations;
using Microsoft.Extensions.DependencyInjection;

namespace DevCraft.Service.Tests.Announce;

/// <summary>
/// Every committed change becomes exactly one fact, with the origin that caused it, and nothing else does (WI-140 R5.1 to
/// R5.5, R1.4, R1.5, Analysis A6).
/// </summary>
[Collection("Service")]
public sealed class AnnouncementOriginTests : IClassFixture<ServiceFactory>, IDisposable
{
    private readonly ServiceFactory _factory;
    private readonly HttpClient _client;
    private readonly AnnouncementRecorder _recorder;

    public AnnouncementOriginTests(ServiceFactory factory)
    {
        _factory = factory;
        _client = factory.Authorized();
        _recorder = new AnnouncementRecorder(factory);
    }

    public void Dispose() => _recorder.Dispose();

    private List<AnnouncementEvent> StatusFacts(Guid workItemId) => _recorder.For(workItemId).Where(e => e.Fact == AnnouncementFact.StatusChange).ToList();

    private List<AnnouncementEvent> Reports(Guid workItemId) => _recorder.For(workItemId).Where(e => e.Fact == AnnouncementFact.ReportAccepted).ToList();

    private Task<HttpResponseMessage> Post(string path, object body) => _client.PostAsJsonAsync(path, body);

    [Fact]
    public async Task AgentReport_Complete_OneStatusEventWithAgentTextAndRunId()
    {
        var seeded = AnnounceSeed.FeatureRun(_factory, FeatureStatus.Research, AgentRunKind.StepAgent);

        await Post($"/api/runs/{seeded.RunId}/complete", new { comment = "Done.", announce = "I found **two** potential risks. See https://example.test" });

        var fact = Assert.Single(StatusFacts(seeded.WorkItemId).Where(e => e.FeatureId == seeded.FeatureId));
        Assert.Equal(AnnounceOrigin.AgentReport, fact.Origin);
        Assert.Equal(seeded.RunId, fact.RunId);
        Assert.Equal("I found two potential risks. See", fact.AgentText);
        Assert.Equal((FeatureStatus?)FeatureStatus.Planning, fact.FeatureTo);
    }

    [Fact]
    public async Task Operator_FeatureMove_OneEventOriginOperator()
    {
        var seeded = AnnounceSeed.FeatureRun(_factory, FeatureStatus.Implementation, AgentRunKind.Review);

        var response = await Post($"/api/features/{seeded.FeatureId}/move", new { target = "Approval", confirmed = true });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var fact = Assert.Single(StatusFacts(seeded.WorkItemId).Where(e => e.FeatureId == seeded.FeatureId));
        Assert.Equal(AnnounceOrigin.Operator, fact.Origin);
        Assert.Null(fact.AgentText);
    }

    [Fact]
    public async Task Automation_EngineBlocksImplementationWithoutPrDossier_OneEventOriginAutomation()
    {
        var seeded = AnnounceSeed.FeatureRun(_factory, FeatureStatus.Implementation, AgentRunKind.StepAgent);
        AnnounceSeed.Silently(_factory, db =>
        {
            var run = db.AgentRuns.Single(r => r.Id == seeded.RunId);
            run.Outcome = AgentRunOutcome.Completed;
            run.Reported = true;
            run.EndedAt = DateTime.UtcNow;
            return db.SaveChanges();
        });

        // Asked through the API, but the loop's changes are Automation.
        await Post("/api/loop/tick", new { });

        var fact = Assert.Single(StatusFacts(seeded.WorkItemId).Where(e => e.FeatureId == seeded.FeatureId));
        Assert.Equal(AnnounceOrigin.Automation, fact.Origin);
        Assert.Equal((FeatureStatus?)FeatureStatus.Blocked, fact.FeatureTo);
    }

    [Fact]
    public async Task Tracker_TrelloWatcherImport_OneEventOriginTracker()
    {
        _factory.Secrets.Values[TrelloConnection.ApiKeySecret] = "0123456789abcdef0123456789abcdef";
        _factory.Secrets.Values[TrelloConnection.TokenSecret] = "ATTA0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
        var project = "Tracked" + Guid.NewGuid().ToString("N")[..6];
        AnnounceSeed.Silently(_factory, db =>
        {
            db.Projects.Add(new Project { Name = project, RemoteRepoUrl = "https://example.test/t" });
            db.TrelloWatchers.Add(new TrelloWatcher { BoardId = "B1", BoardName = "DevCraft", IntakeListId = "L1", IntakeListName = "Incoming", ImportedListId = "L2", ImportedListName = "Imported", IntervalSeconds = 60 });
            return db.SaveChanges();
        });
        _factory.Trello.Cards["L1"] = [new TrelloCard("c1", "Sh0rt1", "Add export", null, "https://trello.com/c/Sh0rt1", [project])];

        await _factory.Services.GetRequiredService<TrelloWatcherMonitor>().PollAsync(force: true, CancellationToken.None);
        _factory.Trello.Cards.Remove("L1");

        var workItemId = AnnounceSeed.Silently(_factory, db => db.WorkItems.Single(w => w.ExternalId == "Sh0rt1").Id);
        var fact = Assert.Single(StatusFacts(workItemId));
        Assert.Equal(AnnounceOrigin.Tracker, fact.Origin);
        Assert.Null(fact.WorkItemFrom);
    }

    [Fact]
    public async Task Manager_FeatureOperation_OneEventOriginManager()
    {
        var seeded = AnnounceSeed.FeatureRun(_factory, FeatureStatus.Implementation, AgentRunKind.Review);
        var operations = _factory.Services.GetRequiredService<FeatureOperations>();

        var result = await operations.MoveAsync(seeded.FeatureId!.Value, FeatureStatus.Approval, confirmed: true, new OperationContext(LogAuthor.Manager));

        Assert.True(result.Result.Ok);
        Assert.Equal(AnnounceOrigin.Manager, Assert.Single(StatusFacts(seeded.WorkItemId).Where(e => e.FeatureId == seeded.FeatureId)).Origin);
    }

    [Fact]
    public async Task Rollup_LastFeatureCompletes_WorkItemEventOriginRollup()
    {
        var seeded = AnnounceSeed.FeatureRun(_factory, FeatureStatus.Approval, AgentRunKind.Review);

        var response = await Post($"/api/features/{seeded.FeatureId}/complete", new { confirmed = true });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var rollup = Assert.Single(StatusFacts(seeded.WorkItemId).Where(e => e.IsWorkItemChange));
        Assert.Equal(AnnounceOrigin.Rollup, rollup.Origin);
        Assert.Equal((WorkItemStatus?)WorkItemStatus.Complete, rollup.WorkItemTo);
    }

    [Fact]
    public async Task ReviewRunComment_PublishesReportAccepted_StatusUnchanged()
    {
        var seeded = AnnounceSeed.FeatureRun(_factory, FeatureStatus.Approval, AgentRunKind.Review);

        await Post($"/api/runs/{seeded.RunId}/comment", new { comment = "No findings.", announce = "The code looks good." });

        var report = Assert.Single(Reports(seeded.WorkItemId));
        Assert.Equal((AgentRunKind?)AgentRunKind.Review, report.RunKind);
        Assert.Equal("The code looks good.", report.AgentText);
        Assert.Empty(StatusFacts(seeded.WorkItemId));
    }

    [Fact]
    public async Task BlockedRunComment_PublishesReportAccepted()
    {
        var seeded = AnnounceSeed.FeatureRun(_factory, FeatureStatus.Blocked, AgentRunKind.Blocked);

        await Post($"/api/runs/{seeded.RunId}/comment", new { comment = "The operator must choose the database." });

        Assert.Equal((AgentRunKind?)AgentRunKind.Blocked, Assert.Single(Reports(seeded.WorkItemId)).RunKind);
        Assert.Empty(StatusFacts(seeded.WorkItemId));
    }

    [Fact]
    public async Task CompleteImplementation_PublishesReportAccepted_StatusUnchanged()
    {
        var seeded = AnnounceSeed.FeatureRun(_factory, FeatureStatus.Implementation, AgentRunKind.StepAgent);

        await Post($"/api/runs/{seeded.RunId}/complete-implementation", new { prTitle = "[WI-1] - Login", prDescription = "## Summary" });

        var report = Assert.Single(Reports(seeded.WorkItemId));
        Assert.Equal((FeatureStatus?)FeatureStatus.Implementation, report.RunStatus);
        Assert.Empty(StatusFacts(seeded.WorkItemId));
    }

    [Theory]
    [InlineData(AgentRunKind.WorkInit)]
    [InlineData(AgentRunKind.Import)]
    public async Task WorkInitAndImportCompletion_PublishReportAccepted(AgentRunKind kind)
    {
        var seeded = AnnounceSeed.WorkItemRun(_factory, kind);
        object body = kind == AgentRunKind.WorkInit
            ? new { projects = new[] { new { projectId = seeded.ProjectId, writes = true } }, features = new[] { new { projectId = seeded.ProjectId, name = "Fix" } } }
            : new { title = "Crash on save" };

        await Post($"/api/runs/{seeded.RunId}/{(kind == AgentRunKind.WorkInit ? "work-init" : "import")}", body);

        Assert.Equal((AgentRunKind?)kind, Assert.Single(Reports(seeded.WorkItemId)).RunKind);
    }

    [Fact]
    public async Task WorkItemRunFail_PublishesStatusAndReportFacts()
    {
        var seeded = AnnounceSeed.WorkItemRun(_factory, AgentRunKind.WorkInit, WorkItemStatus.Ready);

        await Post($"/api/runs/{seeded.RunId}/fail", new { reason = "The tracker could not be read." });

        var status = Assert.Single(StatusFacts(seeded.WorkItemId));
        Assert.Equal((WorkItemStatus?)WorkItemStatus.Unapproved, status.WorkItemTo);
        Assert.Equal((AgentRunOutcome?)AgentRunOutcome.Failed, Assert.Single(Reports(seeded.WorkItemId)).RunOutcome);
    }

    [Fact]
    public async Task ImportRunFail_PublishesReportAcceptedFailed()
    {
        var seeded = AnnounceSeed.WorkItemRun(_factory, AgentRunKind.Import);

        await Post($"/api/runs/{seeded.RunId}/fail", new { reason = "Not found." });

        var report = Assert.Single(Reports(seeded.WorkItemId));
        Assert.Equal(((AgentRunKind?)AgentRunKind.Import, (AgentRunOutcome?)AgentRunOutcome.Failed), (report.RunKind, report.RunOutcome));
    }

    [Fact]
    public async Task StepAgentProgressComment_PublishesNothing()
    {
        var seeded = AnnounceSeed.FeatureRun(_factory, FeatureStatus.Planning, AgentRunKind.StepAgent);

        var response = await Post($"/api/runs/{seeded.RunId}/comment", new { comment = "Halfway there.", announce = "Progress." });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty(_recorder.For(seeded.WorkItemId));
    }

    [Fact]
    public async Task OperatorFeatureComment_WithAnnounce_PublishesNothing()
    {
        var seeded = AnnounceSeed.FeatureRun(_factory, FeatureStatus.Planning, AgentRunKind.Review);

        await Post($"/api/features/{seeded.FeatureId}/log", new { comment = "A note.", announce = "Say this." });

        Assert.Empty(_recorder.For(seeded.WorkItemId));
    }

    [Fact]
    public async Task OperatorUnblock_WithAnnounce_SpeaksStatusWithoutAgentText()
    {
        var seeded = AnnounceSeed.FeatureRun(_factory, FeatureStatus.Blocked, AgentRunKind.Review);

        var response = await Post($"/api/features/{seeded.FeatureId}/unblock", new { comment = "Use SQLite.", announce = "Say this." });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var fact = Assert.Single(StatusFacts(seeded.WorkItemId).Where(e => e.FeatureId == seeded.FeatureId));
        Assert.Equal((AnnounceOrigin.Operator, (string?)null), (fact.Origin, fact.AgentText));
    }

    [Theory]
    [InlineData("unknown")]
    [InlineData("already-reported")]
    [InlineData("wrong-kind")]
    [InlineData("late")]
    [InlineData("stale-unblock")]
    [InlineData("unacknowledged")]
    public async Task RejectedReports_PublishNothing(string why)
    {
        AnnounceSeed.Seeded seeded;
        string path;
        switch (why)
        {
            case "unknown":
                seeded = AnnounceSeed.FeatureRun(_factory, FeatureStatus.Planning, AgentRunKind.StepAgent);
                path = $"/api/runs/{Guid.NewGuid()}/complete";
                break;
            case "already-reported":
                seeded = AnnounceSeed.FeatureRun(_factory, FeatureStatus.Planning, AgentRunKind.StepAgent);
                AnnounceSeed.Silently(_factory, db => { db.AgentRuns.Single(r => r.Id == seeded.RunId).Reported = true; return db.SaveChanges(); });
                path = $"/api/runs/{seeded.RunId}/complete";
                break;
            case "wrong-kind":
                seeded = AnnounceSeed.FeatureRun(_factory, FeatureStatus.Approval, AgentRunKind.Review);
                path = $"/api/runs/{seeded.RunId}/block";
                break;
            case "late":
                seeded = AnnounceSeed.FeatureRun(_factory, FeatureStatus.Planning, AgentRunKind.StepAgent);
                AnnounceSeed.Silently(_factory, db => { db.Features.Single(f => f.Id == seeded.FeatureId).Status = FeatureStatus.Research; return db.SaveChanges(); });
                path = $"/api/runs/{seeded.RunId}/complete";
                break;
            case "stale-unblock":
                seeded = AnnounceSeed.FeatureRun(_factory, FeatureStatus.Blocked, AgentRunKind.Blocked);
                AnnounceSeed.Silently(_factory, db =>
                {
                    db.AgentRuns.Single(r => r.Id == seeded.RunId).Payload = new DevCraft.Core.Automation.ResolverPayload(Guid.NewGuid(), DateTime.UtcNow, FeatureStatus.Research).ToJson();
                    return db.SaveChanges();
                });
                path = $"/api/runs/{seeded.RunId}/unblock";
                break;
            default:
                seeded = AnnounceSeed.FeatureRun(_factory, FeatureStatus.Planning, AgentRunKind.StepAgent);
                AnnounceSeed.Silently(_factory, db =>
                {
                    db.FeatureDocs.Add(new FeatureDoc { FeatureId = seeded.FeatureId!.Value, Type = FileType.Spec, Contents = "# Spec" });
                    db.AgentRuns.Single(r => r.Id == seeded.RunId).ManifestRequestedAt = DateTime.UtcNow;
                    return db.SaveChanges();
                });
                path = $"/api/runs/{seeded.RunId}/complete";
                break;
        }

        var before = _recorder.For(seeded.WorkItemId).Count;
        var response = await Post(path, new { comment = "Report.", announce = "Never spoken." });

        Assert.NotEqual(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(before, _recorder.For(seeded.WorkItemId).Count);
    }

    [Fact]
    public async Task RetriedReport_SecondCall_PublishesNothing()
    {
        var seeded = AnnounceSeed.FeatureRun(_factory, FeatureStatus.Planning, AgentRunKind.StepAgent);
        await Post($"/api/runs/{seeded.RunId}/block", new { comment = "Which database?" });
        var first = _recorder.For(seeded.WorkItemId).Count;

        var retry = await Post($"/api/runs/{seeded.RunId}/block", new { comment = "Which database?" });

        Assert.NotEqual(HttpStatusCode.OK, retry.StatusCode);
        Assert.Equal(first, _recorder.For(seeded.WorkItemId).Count);
    }

    [Fact]
    public async Task AcknowledgeAndPolling_PublishNothing()
    {
        var seeded = AnnounceSeed.FeatureRun(_factory, FeatureStatus.Planning, AgentRunKind.StepAgent);

        await _client.GetAsync($"/api/features/{seeded.FeatureId}/context?runId={seeded.RunId}");
        await _client.GetAsync("/api/board");
        await Post($"/api/runs/{seeded.RunId}/acknowledge", new { items = Array.Empty<object>() });

        Assert.Empty(_recorder.For(seeded.WorkItemId));
    }

    [Theory]
    [InlineData("ready")]
    [InlineData("create")]
    public async Task Operator_DirectContextEndpoint_OriginOperator(string action)
    {
        Guid workItemId;
        if (action == "ready")
        {
            workItemId = AnnounceSeed.WorkItemRun(_factory, AgentRunKind.Import, WorkItemStatus.Unapproved).WorkItemId;
            await Post($"/api/workitems/{workItemId}/ready", new { });
        }
        else
        {
            var response = await Post("/api/workitems", new { name = "Bug - Typo in footer", system = "AdHoc" });
            workItemId = (await response.Content.ReadFromJsonAsync<System.Text.Json.Nodes.JsonObject>())!["id"]!.GetValue<Guid>();
        }

        var fact = Assert.Single(StatusFacts(workItemId));
        Assert.Equal(AnnounceOrigin.Operator, fact.Origin);
    }
}
