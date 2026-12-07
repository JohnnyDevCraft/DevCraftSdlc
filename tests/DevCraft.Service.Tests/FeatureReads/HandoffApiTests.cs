using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using DevCraft.Core.Domain;
using DevCraft.Core.FeatureReads;
using DevCraft.Core.Workflow;

namespace DevCraft.Service.Tests.FeatureReads;

[Collection("Service")]
public sealed class HandoffApiTests : IClassFixture<ServiceFactory>
{
    private readonly ServiceFactory _factory;

    public HandoffApiTests(ServiceFactory factory)
    {
        _factory = factory;
        _factory.CreateClient().Dispose();
    }

    private async Task<JsonObject> Handoff(Guid featureId, Guid? runId = null)
    {
        var response = await _factory.Authorized().GetAsync(FeatureReadRoutes.Handoff(featureId, runId));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return JsonNode.Parse(await ReadAssert.WithinBudget(response))!.AsObject();
    }

    /// <summary>Every item ID across all pages, in order.</summary>
    private async Task<List<JsonObject>> AllItems(Guid featureId, Guid? runId = null)
    {
        var items = new List<JsonObject>();
        var path = FeatureReadRoutes.Handoff(featureId, runId);
        while (true)
        {
            var response = await _factory.Authorized().GetAsync(path);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var page = JsonNode.Parse(await ReadAssert.WithinBudget(response))!.AsObject();
            items.AddRange(page["items"]!.AsArray().Select(i => i!.AsObject()));
            if (!page["hasMore"]!.GetValue<bool>())
            {
                return items;
            }

            var basePath = FeatureReadRoutes.Handoff(featureId, runId);
            path = $"{basePath}{(basePath.Contains('?') ? '&' : '?')}cursor={Uri.EscapeDataString(page["nextCursor"]!.GetValue<string>())}";
        }
    }

    private static List<Guid> Ids(IEnumerable<JsonObject> items) => items.Select(i => i["id"]!.GetValue<Guid>()).ToList();

    private static List<Guid> Ids(JsonObject handoff) => Ids(handoff["items"]!.AsArray().Select(i => i!.AsObject()));

    private static Guid? GuidOrNull(JsonNode? node) => node is null ? null : node.GetValue<Guid>();

    [Fact]
    public async Task ANormalReturnListsTheReviewsAndTheReturn()
    {
        var s = HandoffScenario.Create(_factory);
        var (code, security, back) = s.Cycle();
        var run = s.StartRun();

        var handoff = await Handoff(s.FeatureId, run);

        Assert.True(handoff["boundaryCertain"]!.GetValue<bool>());
        Assert.Equal(back, GuidOrNull(handoff["returnInstructionId"]));
        var ids = Ids(handoff);
        Assert.Equal([code, security, back], ids.Where(i => i == code || i == security || i == back));
        Assert.Equal(new[] { code, security, back }.ToHashSet(), ids.Where(id => id != ids[0]).ToHashSet());
    }

    [Fact]
    public async Task RunStartNoticesAreLeftOut()
    {
        var s = HandoffScenario.Create(_factory);
        s.Cycle();
        var run = s.StartRun();

        var handoff = await Handoff(s.FeatureId, run);

        Assert.DoesNotContain(handoff["items"]!.AsArray(), i => i!["type"]!.GetValue<string>() == "Start");
    }

    [Fact]
    public async Task ThePullRequestEntryAfterTheBoundaryIsListed()
    {
        var s = HandoffScenario.Create(_factory);
        s.Cycle();
        var run = s.StartRun();

        var handoff = await Handoff(s.FeatureId, run);

        Assert.Equal("Complete", handoff["items"]![0]!["type"]!.GetValue<string>());
    }

    [Fact]
    public async Task RepeatedAttemptsUseTheLatestBoundary()
    {
        var s = HandoffScenario.Create(_factory);
        var first = s.Cycle();
        var second = s.Cycle();
        var third = s.Cycle();
        var run = s.StartRun();

        var ids = Ids(await Handoff(s.FeatureId, run));

        Assert.Contains(third.Code, ids);
        Assert.Contains(third.Return, ids);
        Assert.DoesNotContain(second.Code, ids);
        Assert.DoesNotContain(first.Return, ids);
    }

    [Fact]
    public async Task AFailedRunAfterACompletedOneMakesTheBoundaryUncertain()
    {
        var s = HandoffScenario.Create(_factory);
        var first = s.Cycle();
        var second = s.Cycle();
        var failed = s.StartRun();
        s.EndRun(failed, AgentRunOutcome.Failed);
        var note = s.Comment(LogAuthor.Operator, "Try again, the run crashed.");
        var run = s.StartRun();

        var handoff = await Handoff(s.FeatureId, run);
        var items = handoff["items"]!.AsArray().Select(i => i!.AsObject()).ToList();

        Assert.False(handoff["boundaryCertain"]!.GetValue<bool>());
        Assert.False(string.IsNullOrEmpty(handoff["boundaryReason"]!.GetValue<string>()));
        Assert.Contains(note, Ids(items));
        Assert.Contains(second.Return, Ids(items));
        Assert.True(items.Single(i => i["id"]!.GetValue<Guid>() == first.Code)["beforeBoundary"]!.GetValue<bool>());
    }

    [Fact]
    public async Task ATimedOutRunAfterACompletedOneMakesTheBoundaryUncertain()
    {
        var s = HandoffScenario.Create(_factory);
        var first = s.Cycle();
        var second = s.Cycle();
        var timedOut = s.StartRun();
        s.EndRun(timedOut, AgentRunOutcome.TimedOut);
        var run = s.StartRun();

        var handoff = await Handoff(s.FeatureId, run);
        var items = handoff["items"]!.AsArray().Select(i => i!.AsObject()).ToList();

        Assert.False(handoff["boundaryCertain"]!.GetValue<bool>());
        Assert.Contains(second.Security, Ids(items));
        Assert.True(items.Single(i => i["id"]!.GetValue<Guid>() == first.Security)["beforeBoundary"]!.GetValue<bool>());
    }

    [Fact]
    public async Task ABlockedImplementationRunListsTheBlockAndTheUnblock()
    {
        var s = HandoffScenario.Create(_factory);
        s.Cycle();
        var blocked = s.StartRun();
        var block = s.Block(blocked, "I need the token location.");
        var unblock = s.Unblock("It is in the data folder.");
        var run = s.StartRun();

        var handoff = await Handoff(s.FeatureId, run);
        var items = handoff["items"]!.AsArray().Select(i => i!.AsObject()).ToList();

        Assert.Contains(block, Ids(items));
        Assert.Contains(unblock, Ids(items));
        Assert.Equal("block", items.Single(i => i["id"]!.GetValue<Guid>() == block)["reason"]!.GetValue<string>());
    }

    [Fact]
    public async Task LegacyDataWithoutRunsUsesThePrefixFallback()
    {
        var featureId = FeatureSeed.Feature(_factory);
        var review = FeatureSeed.Log(_factory, new FeatureLog { FeatureId = featureId, Type = LogType.Comment, Status = FeatureStatus.Approval, Content = "Old review", LogDate = FeatureSeed.Base, ReviewAgentId = null });
        FeatureSeed.Log(_factory, new FeatureLog { FeatureId = featureId, Type = LogType.Comment, Status = FeatureStatus.Implementation, Content = FeatureLogMessages.ImplementationFinished("Old title"), LogDate = FeatureSeed.Base.AddMinutes(1) });
        var after = FeatureSeed.Log(_factory, new FeatureLog { FeatureId = featureId, Type = LogType.Comment, Status = FeatureStatus.Approval, Content = "Please redo it.", LogDate = FeatureSeed.Base.AddMinutes(2) });

        var handoff = await Handoff(featureId);
        var ids = Ids(handoff);

        Assert.False(handoff["boundaryCertain"]!.GetValue<bool>());
        Assert.Contains(after, ids);
        Assert.Contains(review, ids);
    }

    [Fact]
    public async Task WithNoBoundaryTheWholeHistoryIsListed()
    {
        var featureId = FeatureSeed.Feature(_factory);
        var comments = FeatureSeed.Comments(_factory, featureId, 3);
        FeatureSeed.Log(_factory, new FeatureLog { FeatureId = featureId, Type = LogType.Start, Status = FeatureStatus.Implementation, Content = "StepAgent run started.", LogDate = FeatureSeed.Base.AddHours(1) });

        var handoff = await Handoff(featureId);

        Assert.False(handoff["boundaryCertain"]!.GetValue<bool>());
        Assert.Null(handoff["boundaryLogId"]);
        Assert.Equal(comments, Ids(handoff));
    }

    [Fact]
    public async Task AManualMoveOutOfImplementationIsAnUncertainBoundary()
    {
        var s = HandoffScenario.Create(_factory);
        var started = s.StartRun();
        s.EndRun(started, AgentRunOutcome.Released);
        var move = s.ManualMove(FeatureStatus.Approval);
        var back = s.Return("Not done yet; finish the tests.");
        var run = s.StartRun();

        var handoff = await Handoff(s.FeatureId, run);

        Assert.Equal(move, GuidOrNull(handoff["boundaryLogId"]));
        Assert.False(handoff["boundaryCertain"]!.GetValue<bool>());
        Assert.Contains(back, Ids(handoff));
    }

    [Fact]
    public async Task ALateReviewAfterTheRunStartedIsListedAsSuch()
    {
        var s = HandoffScenario.Create(_factory);
        s.Cycle();
        var run = s.StartRun();
        var late = s.Review(s.ReviewAgentId, "One more finding.");

        var items = (await Handoff(s.FeatureId, run))["items"]!.AsArray().Select(i => i!.AsObject()).ToList();

        Assert.True(items.Single(i => i["id"]!.GetValue<Guid>() == late)["afterRunStart"]!.GetValue<bool>());
        Assert.False(items[0]["afterRunStart"]!.GetValue<bool>());
    }

    [Fact]
    public async Task NewOperatorInputDuringTheRunAppearsOnARead()
    {
        var s = HandoffScenario.Create(_factory);
        s.Cycle();
        var run = s.StartRun();
        var before = (await Handoff(s.FeatureId, run))["newestLogId"]!.GetValue<Guid>();
        var note = s.Comment(LogAuthor.Operator, "Also update the docs.");

        var handoff = await Handoff(s.FeatureId, run);

        Assert.Contains(note, Ids(handoff));
        Assert.Equal(note, handoff["newestLogId"]!.GetValue<Guid>());
        Assert.NotEqual(before, note);
    }

    [Fact]
    public async Task AManagerReturnIsTheReturnInstructionAndUntrusted()
    {
        var s = HandoffScenario.Create(_factory);
        var run1 = s.StartRun();
        s.CompleteImplementation(run1);
        var back = s.Return("Remote: please fix.", LogAuthor.Manager);
        var run = s.StartRun();

        var handoff = await Handoff(s.FeatureId, run);
        var item = handoff["items"]!.AsArray().Select(i => i!.AsObject()).Single(i => i["id"]!.GetValue<Guid>() == back);

        Assert.Equal(back, GuidOrNull(handoff["returnInstructionId"]));
        Assert.Equal("manager", item["reason"]!.GetValue<string>());
        Assert.True(item["untrusted"]!.GetValue<bool>());
    }

    [Fact]
    public async Task DevCraftNoticesAreListed()
    {
        var s = HandoffScenario.Create(_factory);
        var run1 = s.StartRun();
        s.CompleteImplementation(run1);
        var stale = s.StartRun();
        s.SetRun(stale, r => r.Status = FeatureStatus.Implementation);
        var notice = s.LateReport(stale);
        s.Return("Fix it.");
        var run = s.StartRun();

        Assert.Contains(notice, Ids(await Handoff(s.FeatureId, run)));
    }

    [Fact]
    public async Task HandoffPagesStayWithinBudgetAndPageWithoutGaps()
    {
        var s = HandoffScenario.Create(_factory);
        var run1 = s.StartRun();
        s.CompleteImplementation(run1);
        var expected = Enumerable.Range(0, 200).Select(i => s.Review(s.ReviewAgentId, $"Finding {i}: " + new string('f', 400))).ToList();
        var back = s.Return("Address all 200.");
        var run = s.StartRun();

        var ids = Ids(await AllItems(s.FeatureId, run));

        Assert.Equal(ids.Count, ids.Distinct().Count());
        Assert.True(expected.Append(back).All(ids.Contains));
    }

    [Fact]
    public async Task AReviewRunSeesEntriesSinceApprovalAndTheImplementationReport()
    {
        var s = HandoffScenario.Create(_factory);
        s.Cycle();
        var run1 = s.StartRun();
        s.CompleteImplementation(run1);
        var report = s.Db(db => db.FeatureLogs.Where(l => l.FeatureId == s.FeatureId && l.Content!.StartsWith(FeatureLogMessages.ImplementationFinishedPrefix)).OrderByDescending(l => l.LogDate).First().Id);
        var note = s.Comment(LogAuthor.Operator, "Review the cursor code closely.");
        var review = s.StartRun(AgentRunKind.Review, s.ReviewAgentId);

        var handoff = await Handoff(s.FeatureId, review);
        var ids = Ids(handoff);

        Assert.Equal("Review", handoff["runKind"]!.GetValue<string>());
        Assert.Contains(note, ids);
        Assert.Contains(report, ids);
        Assert.Equal(2, ids.Count(id => id == note || id == report));
        Assert.True(ids.Count <= 3);
    }

    [Fact]
    public async Task ABlockedRunSeesTheLatestBlockAndAfter()
    {
        var s = HandoffScenario.Create(_factory);
        var run1 = s.StartRun();
        s.Block(run1, "Old block.");
        s.Unblock("Old answer.");
        var run2 = s.StartRun();
        var block = s.Block(run2, "Which branch?");
        var note = s.Comment(LogAuthor.Operator, "Use master.");
        var blockedRun = s.StartRun(AgentRunKind.Blocked);

        var ids = Ids(await Handoff(s.FeatureId, blockedRun));

        Assert.Equal([block, note], ids);
    }

    [Fact]
    public async Task AnotherStepSeesEntriesSinceThePreviousStepCompleted()
    {
        var s = HandoffScenario.Create(_factory, FeatureStatus.Research);
        s.Comment(LogAuthor.Operator, "Research note.");
        var completed = s.Advance("Research done.");
        var note = s.Comment(LogAuthor.Manager, "Plan for three phases.");
        var planning = s.StartRun();

        var handoff = await Handoff(s.FeatureId, planning);

        Assert.Equal(completed, GuidOrNull(handoff["boundaryLogId"]));
        Assert.Equal([note], Ids(handoff));
    }

    [Fact]
    public async Task TheBoundaryFollowsLogOrderNotTheClock()
    {
        var s = HandoffScenario.Create(_factory);
        var old = s.StartRun();
        s.CompleteImplementation(old);
        s.Return("First return.");
        var latest = s.StartRun();
        s.CompleteImplementation(latest);
        var back = s.Return("Second return.");
        // The reports' clock values disagree with log order, and the two runs share a process ID.
        s.SetRun(latest, r => r.ReportedAt = FeatureSeed.Base);
        var pid = s.Db(db => db.AgentRuns.Single(r => r.Id == latest).ProcessId);
        s.SetRun(old, r => r.ProcessId = pid);
        var run = s.StartRun();

        var handoff = await Handoff(s.FeatureId, run);

        Assert.True(handoff["boundaryCertain"]!.GetValue<bool>());
        Assert.Equal(back, GuidOrNull(handoff["returnInstructionId"]));
        Assert.DoesNotContain(handoff["items"]!.AsArray(), i => i!["id"]!.GetValue<Guid>() == s.Db(db => db.FeatureLogs.Single(l => l.FeatureId == s.FeatureId && l.Content == "First return.").Id));
    }

    [Fact]
    public async Task AFirstImplementationAttemptIsCertainAndScopedToTheStep()
    {
        var s = HandoffScenario.Create(_factory, FeatureStatus.Planning);
        var planningNote = s.Comment(LogAuthor.Operator, "Planning note.");
        s.Advance("Planning done.");
        s.Comment(LogAuthor.Operator, "Analysis note.");
        var analysisDone = s.Advance("Analysis done.");
        var managerNote = s.Comment(LogAuthor.Manager, "Remember the docs.");
        var run = s.StartRun();

        var handoff = await Handoff(s.FeatureId, run);

        Assert.True(handoff["boundaryCertain"]!.GetValue<bool>());
        Assert.Equal("first implementation attempt", handoff["boundaryReason"]!.GetValue<string>());
        Assert.Equal(analysisDone, GuidOrNull(handoff["boundaryLogId"]));
        Assert.Equal([managerNote], Ids(handoff));
        Assert.Null(handoff["returnInstructionId"]);
        Assert.DoesNotContain(planningNote, Ids(handoff));
    }

    [Fact]
    public async Task ALateReportNoticeIsNotTheReturnInstruction()
    {
        var s = HandoffScenario.Create(_factory);
        var run1 = s.StartRun();
        s.CompleteImplementation(run1);
        var stale = s.StartRun();
        s.SetRun(stale, r => r.Status = FeatureStatus.Implementation);
        var notice = s.LateReport(stale);
        // Back to Implementation with no return comment (ManualMove only leaves Implementation, so set the status as a
        // remote or repaired move would).
        s.SetStatus(FeatureStatus.Implementation);
        var run = s.StartRun();

        var handoff = await Handoff(s.FeatureId, run);

        Assert.Contains(notice, Ids(handoff));
        Assert.Null(handoff["returnInstructionId"]);
    }

    [Fact]
    public async Task AReturnAfterALateReportNoticeIsTheReturnInstruction()
    {
        var s = HandoffScenario.Create(_factory);
        var run1 = s.StartRun();
        s.CompleteImplementation(run1);
        var stale = s.StartRun();
        s.SetRun(stale, r => r.Status = FeatureStatus.Implementation);
        s.LateReport(stale);
        var back = s.Return("Real return.");
        var run = s.StartRun();

        Assert.Equal(back, GuidOrNull((await Handoff(s.FeatureId, run))["returnInstructionId"]));
    }

    [Fact]
    public async Task ARunWithoutAProcessIdStillGivesACertainBoundary()
    {
        var s = HandoffScenario.Create(_factory);
        var run1 = s.StartRun(withProcessId: false);
        s.CompleteImplementation(run1);
        var back = s.Return("Fix it.");
        var run = s.StartRun();

        var handoff = await Handoff(s.FeatureId, run);

        Assert.True(handoff["boundaryCertain"]!.GetValue<bool>());
        Assert.Equal(back, GuidOrNull(handoff["returnInstructionId"]));
    }

    [Fact]
    public async Task ARunOfAnotherFeatureIsNotFound()
    {
        var s = HandoffScenario.Create(_factory);
        var other = HandoffScenario.Create(_factory);
        var run = other.StartRun();

        var response = await _factory.Authorized().GetAsync(FeatureReadRoutes.Handoff(s.FeatureId, run));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task TheBootstrapCarriesTheHandoffSummary()
    {
        var s = HandoffScenario.Create(_factory);
        var (_, _, back) = s.Cycle();
        var run = s.StartRun();

        var bootstrap = (await _factory.Authorized().GetFromJsonAsync<JsonObject>(FeatureReadRoutes.Bootstrap(s.FeatureId, run)))!;
        var handoff = bootstrap["handoff"]!;

        Assert.Equal(FeatureReadRoutes.Handoff(s.FeatureId, run), handoff["path"]!.GetValue<string>());
        Assert.Equal(4, handoff["itemCount"]!.GetValue<int>());
        Assert.True(handoff["boundaryCertain"]!.GetValue<bool>());
        Assert.Equal(back, GuidOrNull(handoff["returnInstructionId"]));
    }
}
