using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using DevCraft.Core.Domain;
using DevCraft.Core.Workflow;
using DevCraft.Service.Operations;
using DevCraft.Service.Tests.Fixtures;
using Microsoft.Extensions.DependencyInjection;

namespace DevCraft.Service.Tests.Retrieval;

/// <summary>WI-132 TASK-132, R3.8-R3.10, A7, A8: resolve and reopen through the API.</summary>
[Collection("Service")]
public class ResolveEndpointTests : IClassFixture<ServiceFactory>
{
    private readonly ServiceFactory _factory;
    private readonly HttpClient _client;

    public ResolveEndpointTests(ServiceFactory factory)
    {
        _factory = factory;
        _client = factory.Authorized();
    }

    private FeatureLog Log(Guid id) => _factory.WithDb(db => db.FeatureLogs.Single(l => l.Id == id));

    private Task<HttpResponseMessage> Resolve(Guid featureId, Guid logId, string? note, Guid? runId = null) =>
        _client.PostAsJsonAsync($"/api/features/{featureId}/logs/{logId}/resolve", new { note, runId });

    private Task<HttpResponseMessage> Reopen(Guid featureId, Guid logId, Guid? runId = null) =>
        _client.PostAsJsonAsync($"/api/features/{featureId}/logs/{logId}/reopen", new { runId });

    private Guid Run(Guid featureId, AgentRunKind kind, FeatureStatus status, bool open = true) => _factory.WithDb(db =>
    {
        var run = new AgentRun { Kind = kind, FeatureId = featureId, Status = status, EndedAt = open ? null : DateTime.UtcNow, Reported = !open };
        db.AgentRuns.Add(run);
        db.SaveChanges();
        return run.Id;
    });

    [Fact]
    public async Task ResolveAndReopenIdempotentWithAuditTrail()
    {
        var featureId = RetrievalSeed.Feature(_factory);
        var logId = RetrievalSeed.Logs(_factory, featureId, RetrievalSeed.Comment("finding"))[0];

        var first = await Resolve(featureId, logId, "fixed");
        var second = await Resolve(featureId, logId, "fixed again");

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        var body = JsonNode.Parse(await second.Content.ReadAsStringAsync())!;
        Assert.True(body["resolved"]!.GetValue<bool>());
        Assert.Equal("fixed", body["resolutionNote"]!.GetValue<string>());
        Assert.Equal((LogResolution.Operator, (Guid?)null, "fixed"), (Log(logId).ResolvedBy, Log(logId).ResolvedByRunId, Log(logId).ResolutionNote));

        Assert.Equal(HttpStatusCode.OK, (await Reopen(featureId, logId)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Reopen(featureId, logId)).StatusCode);
        Assert.Null(Log(logId).ResolvedAt);
        Assert.Contains("\"note\":\"fixed\"", Log(logId).ResolutionHistory);

        var index = JsonNode.Parse(await _client.GetStringAsync($"/api/features/{featureId}/logs?resolution=unresolved"))!;
        Assert.Contains(index["items"]!.AsArray(), i => i!["id"]!.GetValue<Guid>() == logId);
    }

    [Fact]
    public async Task ResolveRequiresNoteAndRejectsForeignLog()
    {
        var featureId = RetrievalSeed.Feature(_factory);
        var other = RetrievalSeed.Feature(_factory);
        var logId = RetrievalSeed.Logs(_factory, featureId, RetrievalSeed.Comment("finding"))[0];

        Assert.Equal(HttpStatusCode.BadRequest, (await Resolve(featureId, logId, "  ")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Resolve(other, logId, "note")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Reopen(other, logId)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Resolve(featureId, Guid.NewGuid(), "note")).StatusCode);
        Assert.Null(Log(logId).ResolvedAt);
    }

    [Theory]
    [InlineData(AgentRunKind.StepAgent, FeatureStatus.Implementation)]
    [InlineData(AgentRunKind.Review, FeatureStatus.Approval)]
    [InlineData(AgentRunKind.Blocked, FeatureStatus.Blocked)]
    public async Task AllowedRunKindsResolveAsAgent(AgentRunKind kind, FeatureStatus status)
    {
        var featureId = RetrievalSeed.Feature(_factory, status);
        var logId = RetrievalSeed.Logs(_factory, featureId, RetrievalSeed.Comment("finding", status))[0];
        var runId = Run(featureId, kind, status);

        Assert.Equal(HttpStatusCode.OK, (await Resolve(featureId, logId, "handled", runId)).StatusCode);

        Assert.Equal((LogResolution.Agent, (Guid?)runId), (Log(logId).ResolvedBy, Log(logId).ResolvedByRunId));
    }

    [Fact]
    public async Task ResumedStepRunResolvesOnlyItsBlockAndAnswers()
    {
        var featureId = RetrievalSeed.Feature(_factory, FeatureStatus.Research, iteration: null);
        var earlier = RetrievalSeed.Logs(_factory, featureId, RetrievalSeed.Comment("unrelated earlier note", FeatureStatus.Research, null))[0];
        // As real data has it: the answers and the unblock comment are written while the Feature is Blocked.
        var ids = RetrievalSeed.Logs(_factory, featureId,
            new FeatureLog { Type = LogType.Block, Status = FeatureStatus.Research, Content = "which database?" },
            RetrievalSeed.Comment("use SQLite", FeatureStatus.Blocked, null),
            RetrievalSeed.Comment("Questions answered", FeatureStatus.Blocked, null),
            RetrievalSeed.Comment("step's own note after resuming", FeatureStatus.Research, null));
        var runId = Run(featureId, AgentRunKind.StepAgent, FeatureStatus.Research);

        Assert.Equal(HttpStatusCode.OK, (await Resolve(featureId, ids[0], "answered", runId)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Resolve(featureId, ids[1], "applied", runId)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Resolve(featureId, ids[2], "unblocked", runId)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Resolve(featureId, ids[3], "mine", runId)).StatusCode);
        var refused = await Resolve(featureId, earlier, "not mine", runId);

        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        Assert.Null(Log(earlier).ResolvedAt);
    }

    [Fact]
    public async Task StepRunWithoutBlockAndClosedOrForeignRunsRefused()
    {
        var featureId = RetrievalSeed.Feature(_factory, FeatureStatus.Research, iteration: null);
        var other = RetrievalSeed.Feature(_factory, FeatureStatus.Research, iteration: null);
        var logId = RetrievalSeed.Logs(_factory, featureId, RetrievalSeed.Comment("note", FeatureStatus.Research, null))[0];

        Assert.Equal(HttpStatusCode.Forbidden, (await Resolve(featureId, logId, "n", Run(featureId, AgentRunKind.StepAgent, FeatureStatus.Research))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Resolve(featureId, logId, "n", Run(featureId, AgentRunKind.Blocked, FeatureStatus.Blocked, open: false))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Resolve(featureId, logId, "n", Run(other, AgentRunKind.Blocked, FeatureStatus.Blocked))).StatusCode);
        Assert.Null(Log(logId).ResolvedAt);
    }

    [Fact]
    public async Task ManagerDirectiveCannotResolveOrReopen()
    {
        var featureId = RetrievalSeed.Feature(_factory);
        var logId = RetrievalSeed.Logs(_factory, featureId, RetrievalSeed.Comment("finding"))[0];
        var operations = _factory.Services.GetRequiredService<FeatureOperations>();
        var manager = new OperationContext(LogAuthor.Manager);

        var resolve = await operations.ResolveLogAsync(featureId, logId, "remote says done", null, manager);
        Assert.False(resolve.Result.Ok);
        Assert.Null(Log(logId).ResolvedAt);

        await Resolve(featureId, logId, "operator fixed");
        var reopen = await operations.ReopenLogAsync(featureId, logId, null, manager);
        Assert.False(reopen.Result.Ok);
        Assert.NotNull(Log(logId).ResolvedAt);

        Assert.DoesNotContain(typeof(DevCraft.Core.ManagerSync.Directives.ManagerDirectiveTypes).GetFields().Select(f => f.GetValue(null) as string),
            t => t is not null && (t.Contains("Resolve", StringComparison.OrdinalIgnoreCase) || t.Contains("Reopen", StringComparison.OrdinalIgnoreCase)));
    }

    [Fact]
    public async Task FeatureDetailLogShowsIterationAndResolution()
    {
        var featureId = RetrievalSeed.Feature(_factory, iteration: 2);
        var logId = RetrievalSeed.Logs(_factory, featureId, RetrievalSeed.Comment("finding", iteration: 2))[0];
        await Resolve(featureId, logId, "fixed it");

        var detail = JsonNode.Parse(await _client.GetStringAsync($"/api/features/{featureId}"))!;

        var log = detail["logs"]!.AsArray().Single(l => l!["id"]!.GetValue<Guid>() == logId)!;
        Assert.Equal(2, log["iteration"]!.GetValue<int>());
        Assert.Equal(LogResolution.Operator, log["resolvedBy"]!.GetValue<string>());
        Assert.Equal("fixed it", log["resolutionNote"]!.GetValue<string>());
        Assert.NotNull(log["resolvedAt"]);
    }
}
