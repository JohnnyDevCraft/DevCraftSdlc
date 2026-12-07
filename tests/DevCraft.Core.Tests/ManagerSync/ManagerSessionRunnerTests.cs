using DevCraft.Core.Domain;
using DevCraft.Core.Domain.ManagerSync;
using DevCraft.Core.ManagerSync;
using DevCraft.Core.ManagerSync.Api;

namespace DevCraft.Core.Tests.ManagerSync;

/// <summary>TEST-101 to TEST-105 and TEST-117 (TASK-101, R22 to R24, A11): sessions, acknowledgement and isolation of bad records.</summary>
public class ManagerSessionRunnerTests
{
    [Fact]
    public async Task OnlyProcessedAcknowledges()
    {
        using var db = new ManagerSyncDb();
        var tree = db.AddTree("Shop", "https://github.com/o/shop.git", 1);
        var engine = new ManagerSyncTestEngine(db);
        engine.Api.OnPutBatch = call => call.Batch.EntityType switch
        {
            "projects" => null,
            "repos" => FakeManagerApi.WithStatus(call, ManagerSyncBatchStatus.Failed),
            _ => FakeManagerApi.WithStatus(call, ManagerSyncBatchStatus.Received),
        };

        var outcome = await engine.ScanAndRunAsync();

        Assert.NotNull(db.Record(ManagerSyncEntityType.Projects, tree.Project.Id).AcknowledgedRevision);
        Assert.Null(db.Record(ManagerSyncEntityType.Repos, tree.Repo.Id).AcknowledgedRevision);
        Assert.Equal(ManagerSyncSessionStatus.Partial, engine.Api.Completions.Single().Completion.Status);
        Assert.Equal(ManagerSyncSessionStatus.Partial, outcome.CompletedAs);
        Assert.NotNull(outcome.Error);
        Assert.Equal(6, (await engine.Outbox.PendingAsync()).Count);

        engine.Api.OnPutBatch = call => FakeManagerApi.WithStatus(call, ManagerSyncBatchStatus.Received);
        var none = await engine.ScanAndRunAsync();
        Assert.Equal(ManagerSyncSessionStatus.Failed, none.CompletedAs);
        Assert.Equal(6, (await engine.Outbox.PendingAsync()).Count);
    }

    [Fact]
    public async Task CompletesOnlyWhenEveryBatchProcessed()
    {
        using var db = new ManagerSyncDb();
        db.AddTree("Shop", "https://github.com/o/shop.git", 1);
        var engine = new ManagerSyncTestEngine(db);

        var outcome = await engine.ScanAndRunAsync();

        Assert.Equal(ManagerSyncSessionStatus.Completed, outcome.CompletedAs);
        Assert.Null(outcome.Error);
        Assert.Equal(7, outcome.Processed);
        Assert.Empty(await engine.Outbox.PendingAsync());
        Assert.All(db.Records(), r => Assert.Equal(r.Revision, r.AcknowledgedRevision));
    }

    [Fact]
    public async Task BisectsValidationFailure()
    {
        using var db = new ManagerSyncDb();
        var items = Enumerable.Range(1, 500).Select(i => new WorkItem { Number = i, Name = i == 321 ? "BAD item" : $"Item {i}", DateCreated = ManagerSyncDb.Start }).ToList();
        db.Write(context => context.WorkItems.AddRange(items));
        var bad = items[320];
        var engine = new ManagerSyncTestEngine(db);
        engine.Api.OnPutBatch = call => call.Contains(bad.Id)
            ? FakeManagerApi.Fail<ManagerSyncBatchResult>(ManagerSyncErrorKind.Validation, 422, "The records.0.data.number has already been taken.")
            : null;

        var outcome = await engine.ScanAndRunAsync();

        var held = db.Record(ManagerSyncEntityType.WorkItems, bad.Id);
        Assert.Contains("The records.0.data.number has already been taken.", held.HeldReason);
        Assert.Contains("BAD item", held.HeldReason);
        Assert.False(ManagerSyncValidator.IsValidatorReason(held.HeldReason!));
        Assert.Null(held.AcknowledgedRevision);
        Assert.Equal(499, db.Records().Count(r => r.AcknowledgedRevision == r.Revision));
        Assert.Equal(499, outcome.Processed);
        Assert.Equal(1, outcome.Held);
        var numbers = engine.Api.Batches.Select(b => b.BatchNumber).ToList();
        Assert.Equal(numbers.Count, numbers.Distinct().Count());
        Assert.Equal(ManagerSyncSessionStatus.Partial, outcome.CompletedAs);
        Assert.Null(outcome.Error);

        // The held record stays out until it changes; the next scan and session send nothing.
        await engine.ScanAndRunAsync();
        Assert.Single(engine.Api.Sessions);
    }

    [Fact]
    public async Task PayloadTooLargeHoldsTheRecord()
    {
        using var db = new ManagerSyncDb();
        var project = db.AddProject();
        var engine = new ManagerSyncTestEngine(db);
        engine.Api.OnPutBatch = _ => FakeManagerApi.Fail<ManagerSyncBatchResult>(ManagerSyncErrorKind.PayloadTooLarge, 413, "The request body is too large.");

        var outcome = await engine.ScanAndRunAsync();

        var reason = db.Record(ManagerSyncEntityType.Projects, project.Id).HeldReason!;
        Assert.Contains("too large", reason);
        Assert.Contains("Shop", reason);
        Assert.False(ManagerSyncValidator.IsValidatorReason(reason));
        Assert.Equal(1, outcome.Held);
    }

    [Fact]
    public async Task DuplicateRequestIsSafe()
    {
        using var db = new ManagerSyncDb();
        var project = db.AddProject();
        var engine = new ManagerSyncTestEngine(db);
        var finished = Guid.NewGuid();
        engine.Api.OnCreateSession = request => engine.Api.SessionRequests.Count == 1
            ? ManagerSyncResult<ManagerSyncSession>.Success(FakeManagerApi.Session(finished, request, ManagerSyncSessionStatus.Completed), 200)
            : null;

        var outcome = await engine.ScanAndRunAsync();

        Assert.Equal(2, engine.Api.SessionRequests.Count);
        Assert.NotEqual(engine.Api.SessionRequests[0].ClientRequestId, engine.Api.SessionRequests[1].ClientRequestId);
        Assert.DoesNotContain(engine.Api.Batches, b => b.SessionId == finished);
        Assert.All(engine.Api.Batches, b => Assert.Equal(engine.Api.Sessions[1].Id, b.SessionId));
        Assert.Equal(ManagerSyncSessionStatus.Completed, outcome.CompletedAs);
        Assert.NotNull(db.Record(ManagerSyncEntityType.Projects, project.Id).AcknowledgedRevision);

        // Re-sending a record Manager already has is harmless: its revision is acknowledged again, nothing more.
        var row = db.Record(ManagerSyncEntityType.Projects, project.Id);
        var resend = new ManagerOutgoingRecord(new ManagerSyncRef(ManagerSyncEntityType.Projects, project.Id), row.Revision, false, null, new System.Text.Json.Nodes.JsonObject { ["name"] = "Shop" }, "Shop");
        var again = await engine.Runner.RunAsync(new ManagerSessionPlan(ManagerSyncTestEngine.Context, ManagerSyncTestEngine.Epoch, ManagerSyncType.Incremental, [resend], true));
        Assert.Equal(ManagerSyncSessionStatus.Completed, again.CompletedAs);
        Assert.Equal(row.Revision, db.Record(ManagerSyncEntityType.Projects, project.Id).AcknowledgedRevision);
    }

    [Fact]
    public async Task SessionWithAnotherTypeOrEpochIsNotReused()
    {
        using var db = new ManagerSyncDb();
        db.AddProject();
        var engine = new ManagerSyncTestEngine(db);
        engine.Api.OnCreateSession = request => engine.Api.SessionRequests.Count switch
        {
            1 => ManagerSyncResult<ManagerSyncSession>.Success(FakeManagerApi.Session(Guid.NewGuid(), request with { SyncType = ManagerSyncType.Full }, ManagerSyncSessionStatus.Started), 200),
            2 => ManagerSyncResult<ManagerSyncSession>.Success(FakeManagerApi.Session(Guid.NewGuid(), request with { SourceEpoch = Guid.NewGuid() }, ManagerSyncSessionStatus.Processing), 200),
            _ => null,
        };

        var outcome = await engine.ScanAndRunAsync();

        Assert.Equal(3, engine.Api.SessionRequests.Count);
        Assert.Equal(ManagerSyncSessionStatus.Completed, outcome.CompletedAs);
        Assert.All(engine.Api.Batches, b => Assert.Equal(engine.Api.Sessions[2].Id, b.SessionId));
    }

    [Fact]
    public async Task InterruptedSessionIsReplaced()
    {
        using var db = new ManagerSyncDb();
        var tree = db.AddTree("Shop", "https://github.com/o/shop.git", 1);
        var engine = new ManagerSyncTestEngine(db);
        engine.Api.OnPutBatch = call => engine.Api.Batches.Count == 2 ? throw new InvalidOperationException("service stopped") : null;

        await Assert.ThrowsAsync<InvalidOperationException>(() => engine.ScanAndRunAsync());

        var restarted = new ManagerSyncTestEngine(db);
        var outcome = await restarted.ScanAndRunAsync();

        var first = engine.Api.Sessions.Single();
        var second = restarted.Api.Sessions.Single();
        Assert.NotEqual(first.Id, second.Id);
        Assert.NotEqual(first.ClientRequestId, second.ClientRequestId);
        var sent = restarted.Api.Batches.SelectMany(b => b.Batch.Records).Select(r => r.SourceId).ToList();
        Assert.DoesNotContain(tree.Project.Id, sent);
        Assert.DoesNotContain(tree.Repo.Id, sent);
        Assert.Equal([tree.WorkItem.Id, tree.Link.Id, tree.Feature.Id, tree.Doc.Id, tree.Log.Id], sent);
        Assert.Equal(ManagerSyncSessionStatus.Completed, outcome.CompletedAs);
    }

    [Fact]
    public async Task StaleRevisionNotReAcknowledged()
    {
        using var db = new ManagerSyncDb();
        var project = db.AddProject();
        var engine = new ManagerSyncTestEngine(db);
        await engine.Scanner.ScanAsync();
        var sentRevision = db.Record(ManagerSyncEntityType.Projects, project.Id).Revision;
        engine.Api.OnPutBatch = call =>
        {
            // A local edit lands while the batch is in flight; Manager skips nothing it was not sent.
            db.Write(context => context.Projects.Single(p => p.Id == project.Id).Name = "Shop renamed");
            engine.Scanner.ScanOneAsync(ManagerSyncEntityType.Projects, project.Id).GetAwaiter().GetResult();
            return null;
        };

        await engine.Runner.RunAsync(new ManagerSessionPlan(ManagerSyncTestEngine.Context, ManagerSyncTestEngine.Epoch, ManagerSyncType.Incremental, await engine.Outbox.PendingAsync(), true));

        var row = db.Record(ManagerSyncEntityType.Projects, project.Id);
        Assert.Equal(sentRevision, row.AcknowledgedRevision);
        Assert.True(row.Revision > sentRevision);
        Assert.Single(await engine.Outbox.PendingAsync());
    }

    [Fact]
    public async Task PersistentBatch5xxIsIsolated()
    {
        using var db = new ManagerSyncDb();
        var items = Enumerable.Range(1, 40).Select(i => new WorkItem { Number = i, Name = $"Item {i}", DateCreated = ManagerSyncDb.Start }).ToList();
        db.Write(context => context.WorkItems.AddRange(items));
        var bad = items[17];
        var engine = new ManagerSyncTestEngine(db);
        engine.Api.OnPutBatch = call => call.Contains(bad.Id)
            ? FakeManagerApi.Fail<ManagerSyncBatchResult>(ManagerSyncErrorKind.ServerFailure, 500, "Manager could not be reached or failed (HTTP 500).")
            : null;

        // A server-wide outage (the heartbeat fails too) only backs off, however long it lasts.
        for (var cycle = 0; cycle < 4; cycle++)
        {
            var outage = await engine.ScanAndPushAsync(heartbeatHealthy: false);
            Assert.Equal(ManagerSyncErrorKind.ServerFailure, outage.Error!.Kind);
        }

        Assert.DoesNotContain(db.Records(), r => r.HeldReason is not null);

        // The server is otherwise up: two cycles still back off, the third isolates the record.
        for (var cycle = 0; cycle < 2; cycle++)
        {
            var failing = await engine.ScanAndPushAsync();
            Assert.Equal(ManagerSyncErrorKind.ServerFailure, failing.Error!.Kind);
            Assert.DoesNotContain(db.Records(), r => r.HeldReason is not null);
        }

        var third = await engine.ScanAndPushAsync();

        Assert.Null(third.Error);
        Assert.Equal(ManagerSyncHoldReasons.ServerError, db.Record(ManagerSyncEntityType.WorkItems, bad.Id).HeldReason);
        Assert.False(ManagerSyncValidator.IsValidatorReason(ManagerSyncHoldReasons.ServerError));
        Assert.Equal(39, db.Records().Count(r => r.AcknowledgedRevision == r.Revision));
        var numbers = engine.Api.Batches.GroupBy(b => b.SessionId).SelectMany(g => g.Select(b => b.BatchNumber).GroupBy(n => n).Where(n => n.Count() > 1));
        Assert.Empty(numbers);
    }

    [Fact]
    public async Task FailuresInBetweenRestartTheCount()
    {
        using var db = new ManagerSyncDb();
        var project = db.AddProject();
        var engine = new ManagerSyncTestEngine(db);
        var fail = true;
        engine.Api.OnPutBatch = _ => fail ? FakeManagerApi.Fail<ManagerSyncBatchResult>(ManagerSyncErrorKind.ServerFailure, 503, "down") : null;

        await engine.ScanAndPushAsync();
        await engine.ScanAndPushAsync();
        engine.Api.OnCreateSession = request => FakeManagerApi.Fail<ManagerSyncSession>(ManagerSyncErrorKind.ServerFailure, 502, "down");
        await engine.ScanAndPushAsync();
        engine.Api.OnCreateSession = null;
        await engine.ScanAndPushAsync();

        Assert.Null(db.Record(ManagerSyncEntityType.Projects, project.Id).HeldReason);
    }

    [Fact]
    public async Task RefusedEmptyFullBatchStopsTheSession()
    {
        using var db = new ManagerSyncDb();
        var engine = new ManagerSyncTestEngine(db);
        engine.Api.OnPutBatch = call => call.Batch.Records.Count == 0
            ? FakeManagerApi.Fail<ManagerSyncBatchResult>(ManagerSyncErrorKind.Validation, 422, "The records field is required.")
            : null;

        var outcome = await engine.Runner.RunAsync(new ManagerSessionPlan(ManagerSyncTestEngine.Context, ManagerSyncTestEngine.Epoch, ManagerSyncType.Full, [], true));

        Assert.Equal(ManagerSyncErrorKind.Validation, outcome.Error!.Kind);
        Assert.Single(engine.Api.Batches);
        Assert.Equal(ManagerSyncSessionStatus.Failed, outcome.CompletedAs);
    }

    [Fact]
    public async Task EmptyFullBatchWithRepeated5xxStopsTheSession()
    {
        using var db = new ManagerSyncDb();
        var engine = new ManagerSyncTestEngine(db);
        engine.Api.OnPutBatch = _ => FakeManagerApi.Fail<ManagerSyncBatchResult>(ManagerSyncErrorKind.ServerFailure, 500, "down");

        for (var cycle = 0; cycle < ManagerBatchFailureTracker.Threshold; cycle++)
        {
            var push = await engine.ScanAndPushAsync(capabilities: [ManagerSyncCapabilities.SafeFullSync], reconcile: true);
            Assert.Equal(ManagerSyncErrorKind.ServerFailure, push.Error!.Kind);
        }
    }

    [Fact]
    public async Task ChildOfARecordHeldInTheSessionIsNotSent()
    {
        using var db = new ManagerSyncDb();
        var tree = db.AddTree("Shop", "https://github.com/o/shop.git", 1);
        var engine = new ManagerSyncTestEngine(db);
        var projectFixed = false;
        engine.Api.OnPutBatch = call => call.Batch.EntityType switch
        {
            "projects" when !projectFixed => FakeManagerApi.Fail<ManagerSyncBatchResult>(ManagerSyncErrorKind.Validation, 422, "The data.name is invalid."),
            "repos" or "work_item_projects" or "features" when !projectFixed =>
                FakeManagerApi.Fail<ManagerSyncBatchResult>(ManagerSyncErrorKind.Validation, 422, "The parent project does not exist."),
            _ => null,
        };

        var first = await engine.ScanAndRunAsync();

        Assert.Equal(1, first.Held);
        Assert.DoesNotContain(engine.Api.Batches, b => b.Contains(tree.Repo.Id) || b.Contains(tree.Feature.Id) || b.Contains(tree.Doc.Id));
        Assert.Null(db.Record(ManagerSyncEntityType.Repos, tree.Repo.Id).HeldReason);
        Assert.NotEqual(ManagerSyncSessionStatus.Completed, first.CompletedAs);

        // The operator fixes the project; its children were never refused, so they follow it up.
        projectFixed = true;
        db.Write(context => context.Projects.Single().Name = "Shop fixed");
        await engine.ScanAndRunAsync();

        Assert.All(db.Records(), r => Assert.Null(r.HeldReason));
        Assert.All(db.Records(), r => Assert.Equal(r.Revision, r.AcknowledgedRevision));
    }

    [Fact]
    public async Task Persistent5xxIsIsolatedWhileOtherRecordsKeepChanging()
    {
        using var db = new ManagerSyncDb();
        var items = Enumerable.Range(1, 40).Select(i => new WorkItem { Number = i, Name = $"Item {i}", DateCreated = ManagerSyncDb.Start }).ToList();
        db.Write(context => context.WorkItems.AddRange(items));
        var bad = items[17];
        var engine = new ManagerSyncTestEngine(db);
        engine.Api.OnPutBatch = call => call.Contains(bad.Id)
            ? FakeManagerApi.Fail<ManagerSyncBatchResult>(ManagerSyncErrorKind.ServerFailure, 500, "Manager could not be reached or failed (HTTP 500).")
            : null;

        // Agents keep writing, so every cycle's work item batch has different content.
        for (var cycle = 0; cycle < ManagerBatchFailureTracker.Threshold - 1; cycle++)
        {
            db.AddWorkItem(100 + cycle);
            var failing = await engine.ScanAndPushAsync();
            Assert.Equal(ManagerSyncErrorKind.ServerFailure, failing.Error!.Kind);
        }

        db.AddWorkItem(200);
        var third = await engine.ScanAndPushAsync();

        Assert.Null(third.Error);
        Assert.Equal(ManagerSyncHoldReasons.ServerError, db.Record(ManagerSyncEntityType.WorkItems, bad.Id).HeldReason);
        Assert.Single(db.Records(), r => r.HeldReason is not null);
    }

    [Fact]
    public async Task BatchOutageOnHealthyCyclesHoldsNothing()
    {
        using var db = new ManagerSyncDb();
        db.AddProject();
        db.Write(context => context.WorkItems.AddRange(Enumerable.Range(1, 40).Select(i => new WorkItem { Number = i, Name = $"Item {i}", DateCreated = ManagerSyncDb.Start })));
        var engine = new ManagerSyncTestEngine(db);
        engine.Api.OnPutBatch = _ => FakeManagerApi.Fail<ManagerSyncBatchResult>(ManagerSyncErrorKind.ServerFailure, 500, "down");

        // The heartbeat answers, but every batch fails: an outage of the batch endpoint, not a poison record.
        for (var cycle = 0; cycle < ManagerBatchFailureTracker.Threshold * 3; cycle++)
        {
            var push = await engine.ScanAndPushAsync();
            Assert.Equal(ManagerSyncErrorKind.ServerFailure, push.Error!.Kind);
        }

        Assert.DoesNotContain(db.Records(), r => r.HeldReason is not null);

        // When Manager recovers, everything syncs without any record being edited.
        engine.Api.OnPutBatch = null;
        var recovered = await engine.ScanAndPushAsync();
        Assert.Null(recovered.Error);
        Assert.All(db.Records(), r => Assert.Equal(r.Revision, r.AcknowledgedRevision));
    }

    [Fact]
    public async Task BothHalvesFailingStopsTheIsolationWithoutHolding()
    {
        using var db = new ManagerSyncDb();
        var items = Enumerable.Range(1, 40).Select(i => new WorkItem { Number = i, Name = $"Item {i}", DateCreated = ManagerSyncDb.Start }).ToList();
        db.Write(context => context.WorkItems.AddRange(items));
        var engine = new ManagerSyncTestEngine(db);
        var (first, second) = (items[3], items[33]);
        engine.Api.OnPutBatch = call => call.Contains(first.Id) || call.Contains(second.Id)
            ? FakeManagerApi.Fail<ManagerSyncBatchResult>(ManagerSyncErrorKind.ServerFailure, 500, "down")
            : null;

        for (var cycle = 0; cycle < ManagerBatchFailureTracker.Threshold; cycle++)
        {
            var push = await engine.ScanAndPushAsync();
            Assert.Equal(ManagerSyncErrorKind.ServerFailure, push.Error!.Kind);
        }

        Assert.DoesNotContain(db.Records(), r => r.HeldReason is not null);
    }

    [Fact]
    public async Task ServerErrorHoldIsRetriedAfterTheRetryWindow()
    {
        using var db = new ManagerSyncDb();
        var items = Enumerable.Range(1, 40).Select(i => new WorkItem { Number = i, Name = $"Item {i}", DateCreated = ManagerSyncDb.Start }).ToList();
        db.Write(context => context.WorkItems.AddRange(items));
        var bad = items[17];
        var engine = new ManagerSyncTestEngine(db);
        var poisoned = true;
        engine.Api.OnPutBatch = call => poisoned && call.Contains(bad.Id)
            ? FakeManagerApi.Fail<ManagerSyncBatchResult>(ManagerSyncErrorKind.ServerFailure, 500, "down")
            : null;
        for (var cycle = 0; cycle < ManagerBatchFailureTracker.Threshold; cycle++)
        {
            await engine.ScanAndPushAsync();
        }

        Assert.Equal(ManagerSyncHoldReasons.ServerError, db.Record(ManagerSyncEntityType.WorkItems, bad.Id).HeldReason);

        // Manager is fixed. Inside the window the hold stays; after it the record is sent again unedited.
        poisoned = false;
        db.Clock.UtcNow += ManagerSyncHoldReasons.ServerErrorRetryAfter - TimeSpan.FromMinutes(1);
        await engine.ScanAndPushAsync();
        Assert.Equal(ManagerSyncHoldReasons.ServerError, db.Record(ManagerSyncEntityType.WorkItems, bad.Id).HeldReason);

        db.Clock.UtcNow += TimeSpan.FromMinutes(2);
        var retried = await engine.ScanAndPushAsync();

        Assert.Null(retried.Error);
        var row = db.Record(ManagerSyncEntityType.WorkItems, bad.Id);
        Assert.Null(row.HeldReason);
        Assert.Equal(row.Revision, row.AcknowledgedRevision);
    }

    /// <summary>
    /// PR #8 review 3, item 1: a held record that still makes Manager fail after the retry window is sent alone, after the
    /// rest of its type, and held again in that same cycle; every other record of its type and of the types after it is
    /// acknowledged, so a record that stays poisoned never stops the push.
    /// </summary>
    [Fact]
    public async Task StillPoisonedRecordIsHeldAgainInTheRetryCycleWithoutStoppingThePush()
    {
        using var db = new ManagerSyncDb();
        var items = Enumerable.Range(1, 40).Select(i => new WorkItem { Number = i, Name = $"Item {i}", DateCreated = ManagerSyncDb.Start }).ToList();
        db.Write(context => context.WorkItems.AddRange(items));
        var bad = items[17];
        var engine = new ManagerSyncTestEngine(db);
        engine.Api.OnPutBatch = call => call.Contains(bad.Id)
            ? FakeManagerApi.Fail<ManagerSyncBatchResult>(ManagerSyncErrorKind.ServerFailure, 500, "down")
            : null;
        for (var cycle = 0; cycle < ManagerBatchFailureTracker.Threshold; cycle++)
        {
            await engine.ScanAndPushAsync();
        }

        Assert.Equal(ManagerSyncHoldReasons.ServerError, db.Record(ManagerSyncEntityType.WorkItems, bad.Id).HeldReason);

        // The record is never fixed. After the window, a sibling of its type and a later tree both need sending.
        db.Clock.UtcNow += ManagerSyncHoldReasons.ServerErrorRetryAfter + TimeSpan.FromMinutes(1);
        db.Write(context => context.WorkItems.Single(w => w.Id == items[3].Id).Name = "Item 4 edited");
        db.AddTree("Later", "https://github.com/o/later.git", 99);
        var before = engine.Api.Batches.Count;
        var retried = await engine.ScanAndPushAsync();

        Assert.Null(retried.Error);
        Assert.Equal(ManagerSyncHoldReasons.ServerError, db.Record(ManagerSyncEntityType.WorkItems, bad.Id).HeldReason);
        Assert.All(db.Records().Where(r => r.SourceId != bad.Id), r => Assert.Equal(r.Revision, r.AcknowledgedRevision));
        var probes = engine.Api.Batches.Skip(before).Where(c => c.Contains(bad.Id)).ToList();
        Assert.Single(Assert.Single(probes).Batch.Records);
    }

    /// <summary>PR #8 review 3, item 1: a probe that fails while the heartbeat fails is not held again; the outage stops the session.</summary>
    [Fact]
    public async Task ProbeFailingDuringAnOutageIsNotHeldAgain()
    {
        using var db = new ManagerSyncDb();
        var items = Enumerable.Range(1, 8).Select(i => new WorkItem { Number = i, Name = $"Item {i}", DateCreated = ManagerSyncDb.Start }).ToList();
        db.Write(context => context.WorkItems.AddRange(items));
        var bad = items[5];
        var engine = new ManagerSyncTestEngine(db);
        engine.Api.OnPutBatch = call => call.Contains(bad.Id)
            ? FakeManagerApi.Fail<ManagerSyncBatchResult>(ManagerSyncErrorKind.ServerFailure, 500, "down")
            : null;
        for (var cycle = 0; cycle < ManagerBatchFailureTracker.Threshold; cycle++)
        {
            await engine.ScanAndPushAsync();
        }

        var heldAt = db.Record(ManagerSyncEntityType.WorkItems, bad.Id).UpdatedAt;
        db.Clock.UtcNow += ManagerSyncHoldReasons.ServerErrorRetryAfter + TimeSpan.FromMinutes(1);
        var outage = await engine.ScanAndPushAsync(heartbeatHealthy: false);

        Assert.Equal(ManagerSyncErrorKind.ServerFailure, outage.Error!.Kind);
        Assert.Equal(heldAt, db.Record(ManagerSyncEntityType.WorkItems, bad.Id).UpdatedAt);
    }
}
