using DevCraft.Core.Domain;
using DevCraft.Core.Domain.ManagerSync;
using DevCraft.Core.ManagerSync;
using DevCraft.Core.ManagerSync.Api;

namespace DevCraft.Core.Tests.ManagerSync.Holds;

/// <summary>
/// TEST-052 to TEST-058 (TASK-051 to TASK-053a, R9, R13): a named 422 holds only its record, a missing parent is recovered
/// automatically and boundedly, and a data rejection never loops.
/// </summary>
public class ManagerHoldRecoveryTests
{
    private static readonly TimeSpan Later = TimeSpan.FromMinutes(20);

    [Fact]
    public async Task NamedRejectionHoldsOnlyThatRecord()
    {
        using var db = new ManagerSyncDb();
        var items = Items(db, 10);
        var bad = items[4];
        var engine = new ManagerSyncTestEngine(db);
        engine.Api.OnPutBatch = call => call.Contains(bad.Id) ? HoldScenario.Invalid("work_items", bad.Id) : null;

        var outcome = await engine.ScanAndRunAsync();

        var held = db.Record(ManagerSyncEntityType.WorkItems, bad.Id);
        Assert.Equal(ManagerHoldKind.Rejected, held.HoldKind);
        Assert.Contains("The name field is required.", held.HeldReason);
        Assert.Equal(ManagerHoldRetryPolicy.MaxAttempts, held.HoldAttempts);
        Assert.Null(held.AcknowledgedRevision);
        Assert.Equal(9, db.Records().Count(r => r.AcknowledgedRevision == r.Revision));
        // One refused batch, then the rest in one resend: no bisection.
        Assert.Equal(2, engine.Api.Batches.Count);
        Assert.Equal(9, engine.Api.Batches[1].Batch.Records.Count);
        Assert.Equal(1, outcome.Held);
        Assert.Equal(ManagerSyncSessionStatus.Partial, outcome.CompletedAs);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task UnrelatedRecordsContinueAfterRejection(bool named)
    {
        using var db = new ManagerSyncDb();
        var items = Items(db, 600);
        var trees = Enumerable.Range(1, 3).Select(i => db.AddTree($"P{i}", $"https://github.com/o/p{i}.git", 1000 + i)).ToList();
        var bad = items[437];
        var engine = new ManagerSyncTestEngine(db);
        engine.Api.OnPutBatch = call => call.Contains(bad.Id)
            ? named ? HoldScenario.Invalid("work_items", bad.Id) : HoldScenario.Reasonless()
            : null;

        var outcome = await engine.ScanAndRunAsync();

        Assert.Null(outcome.Error);
        Assert.Single(engine.Api.Sessions);
        Assert.NotNull(db.Record(ManagerSyncEntityType.WorkItems, bad.Id).HeldReason);
        Assert.All(db.Records().Where(r => r.SourceId != bad.Id), r => Assert.Equal(r.Revision, r.AcknowledgedRevision));
        Assert.Equal(db.Records().Count - 1, outcome.Processed);
        Assert.All(trees, t => Assert.NotNull(db.Record(ManagerSyncEntityType.FeatureLogs, t.Log.Id).AcknowledgedRevision));
    }

    [Fact]
    public async Task MissingParentChildRetriesAfterParentAck()
    {
        using var db = new ManagerSyncDb();
        var tree = db.AddTree("Shop", "https://github.com/o/shop.git", 1);
        var engine = new ManagerSyncTestEngine(db);
        var firstCycle = true;
        var parentResent = false;
        engine.Api.OnPutBatch = call =>
        {
            if (call.Contains(tree.WorkItem.Id) && !firstCycle)
            {
                parentResent = true;
            }

            return call.Contains(tree.Feature.Id) && !parentResent
                ? HoldScenario.MissingParent("features", tree.Feature.Id, "work_items", tree.WorkItem.Id)
                : null;
        };

        await engine.ScanAndPushAsync();
        firstCycle = false;
        var held = db.Record(ManagerSyncEntityType.Features, tree.Feature.Id);
        Assert.Equal(ManagerHoldKind.Dependency, held.HoldKind);
        Assert.Equal(ManagerSyncEntityType.WorkItems, held.HeldParentType);
        Assert.Equal(tree.WorkItem.Id, held.HeldParentSourceId);
        Assert.Equal(1, held.HoldAttempts);
        Assert.Equal(ManagerSyncDb.Start + ManagerHoldRetryPolicy.Delay(1), held.NextAttemptAt);

        // The parent changes and is acknowledged later; the child is never edited.
        db.Clock.UtcNow += Later;
        db.Write(context => context.WorkItems.Single().Name = "Shop work renamed");
        await engine.ScanAndPushAsync();
        Assert.NotNull(db.Record(ManagerSyncEntityType.Features, tree.Feature.Id).HeldReason);

        db.Clock.UtcNow += Later;
        var before = engine.Api.Batches.Count;
        await engine.ScanAndPushAsync();

        var row = db.Record(ManagerSyncEntityType.Features, tree.Feature.Id);
        Assert.Null(row.HeldReason);
        Assert.Equal(ManagerHoldKind.None, row.HoldKind);
        Assert.Equal(row.Revision, row.AcknowledgedRevision);
        Assert.Equal(held.Revision, row.Revision);
        Assert.Contains(engine.Api.Batches.Skip(before), b => b.Contains(tree.Feature.Id) && b.Processed);
        Assert.Empty(db.Held());
    }

    [Fact]
    public async Task AckedButMissingParentIsResentForChild()
    {
        using var db = new ManagerSyncDb();
        var tree = db.AddTree("Shop", "https://github.com/o/shop.git", 1);
        var engine = new ManagerSyncTestEngine(db);
        var managerHasParent = true;
        engine.Api.OnPutBatch = call =>
        {
            if (call.Contains(tree.WorkItem.Id))
            {
                managerHasParent = true;
            }

            return call.Contains(tree.Feature.Id) && !managerHasParent
                ? HoldScenario.MissingParent("features", tree.Feature.Id, "work_items", tree.WorkItem.Id)
                : null;
        };
        await engine.ScanAndPushAsync();
        var workItemBefore = db.Record(ManagerSyncEntityType.WorkItems, tree.WorkItem.Id);

        // Manager loses the Work Item; the Feature changes and is refused for its missing parent.
        managerHasParent = false;
        db.Write(context => context.Features.Single().Name = "Shop feature renamed");
        await engine.ScanAndPushAsync();
        Assert.Equal(ManagerHoldKind.Dependency, db.Record(ManagerSyncEntityType.Features, tree.Feature.Id).HoldKind);

        db.Clock.UtcNow += Later;
        var before = engine.Api.Batches.Count;
        await engine.ScanAndPushAsync();

        var sent = engine.Api.Batches.Skip(before).ToList();
        var parentBatch = sent.FindIndex(b => b.Contains(tree.WorkItem.Id));
        var childBatch = sent.FindIndex(b => b.Contains(tree.Feature.Id));
        Assert.True(parentBatch >= 0 && childBatch > parentBatch);
        var workItem = db.Record(ManagerSyncEntityType.WorkItems, tree.WorkItem.Id);
        Assert.True(workItem.Revision > workItemBefore.Revision);
        Assert.Equal(workItem.Revision, workItem.AcknowledgedRevision);
        var feature = db.Record(ManagerSyncEntityType.Features, tree.Feature.Id);
        Assert.Null(feature.HeldReason);
        Assert.Equal(feature.Revision, feature.AcknowledgedRevision);
        Assert.Equal(workItemBefore.DtoHash, workItem.DtoHash);
        Assert.All(engine.Api.SessionRequests, r => Assert.Equal(ManagerSyncTestEngine.Epoch, r.SourceEpoch));
    }

    /// <summary>
    /// TEST-054a, excluded variant: a Feature of an eligible Project whose Repo belongs to a local-only Project. The Repo is
    /// excluded, so it is never resent for the Feature, which stays held with Manager's reason.
    /// </summary>
    [Fact]
    public async Task ExcludedParentIsNotResentAndChildStaysHeld()
    {
        using var db = new ManagerSyncDb();
        var tree = db.AddTree("Shop", "https://github.com/o/shop.git", 1);
        var local = db.AddProject("Local", "");
        var localRepo = new Repo { ProjectId = local.Id, FolderName = "local-1" };
        db.Write(context =>
        {
            context.Repos.Add(localRepo);
            context.Features.Single().RepoId = localRepo.Id;
        });
        var engine = new ManagerSyncTestEngine(db);
        engine.Api.OnPutBatch = call => call.Contains(tree.Feature.Id)
            ? HoldScenario.MissingParent("features", tree.Feature.Id, "repos", localRepo.Id)
            : null;
        await engine.ScanAndPushAsync();
        Assert.Equal(ManagerHoldKind.Dependency, db.Record(ManagerSyncEntityType.Features, tree.Feature.Id).HoldKind);

        db.Clock.UtcNow += Later;
        var before = engine.Api.Batches.Count;
        await engine.ScanAndPushAsync();

        Assert.DoesNotContain(engine.Api.Batches.Skip(before), b => b.Contains(localRepo.Id) || b.Contains(tree.Feature.Id));
        Assert.DoesNotContain(db.Records(), r => r.SourceId == localRepo.Id);
        var feature = db.Record(ManagerSyncEntityType.Features, tree.Feature.Id);
        Assert.Equal(ManagerHoldKind.Dependency, feature.HoldKind);
        Assert.Contains("has not been synchronized", feature.HeldReason);
    }

    [Fact]
    public async Task DependencyRetryIsCappedWithBackoff()
    {
        using var db = new ManagerSyncDb();
        var tree = db.AddTree("Shop", "https://github.com/o/shop.git", 1);
        var engine = new ManagerSyncTestEngine(db);
        await engine.ScanAndPushAsync();
        engine.Api.OnPutBatch = call => call.Contains(tree.Feature.Id)
            ? HoldScenario.MissingParent("features", tree.Feature.Id, "work_items", tree.WorkItem.Id)
            : null;
        db.Write(context => context.Features.Single().Name = "Shop feature renamed");
        var start = engine.Api.Batches.Count;

        for (var attempt = 1; attempt <= ManagerHoldRetryPolicy.MaxAttempts; attempt++)
        {
            var heldAt = db.Clock.UtcNow;
            await engine.ScanAndPushAsync();
            var row = db.Record(ManagerSyncEntityType.Features, tree.Feature.Id);
            Assert.Equal(attempt, row.HoldAttempts);
            Assert.Equal(heldAt + ManagerHoldRetryPolicy.Delay(attempt), row.NextAttemptAt);

            // Inside the backoff nothing is retried.
            db.Clock.UtcNow += ManagerHoldRetryPolicy.Delay(attempt) - TimeSpan.FromSeconds(1);
            var inside = engine.Api.Batches.Count;
            await engine.ScanAndPushAsync();
            Assert.DoesNotContain(engine.Api.Batches.Skip(inside), b => b.Contains(tree.Feature.Id));
            db.Clock.UtcNow += TimeSpan.FromSeconds(1);
        }

        for (var cycle = 0; cycle < 4; cycle++)
        {
            db.Clock.UtcNow += Later;
            await engine.ScanAndPushAsync();
        }

        var sent = engine.Api.Batches.Skip(start).ToList();
        Assert.Equal(ManagerHoldRetryPolicy.MaxAttempts, sent.Count(b => b.Contains(tree.Feature.Id)));
        Assert.Equal(ManagerHoldRetryPolicy.MaxAttempts - 1, sent.Count(b => b.Contains(tree.WorkItem.Id)));
        Assert.Equal(ManagerHoldKind.Dependency, db.Record(ManagerSyncEntityType.Features, tree.Feature.Id).HoldKind);
    }

    [Fact]
    public async Task DataRejectionIsNotResentInLoop()
    {
        using var db = new ManagerSyncDb();
        var items = Items(db, 3);
        var bad = items[1];
        var engine = new ManagerSyncTestEngine(db);
        engine.Api.OnPutBatch = call => call.Contains(bad.Id) ? HoldScenario.Invalid("work_items", bad.Id) : null;
        await engine.ScanAndPushAsync();
        Assert.Equal(1, SentCount());

        for (var cycle = 0; cycle < 5; cycle++)
        {
            db.Clock.UtcNow += Later;
            await engine.ScanAndPushAsync();
        }

        Assert.Equal(1, SentCount());

        db.Write(context => context.WorkItems.Single(w => w.Id == bad.Id).Name = "Item 2 edited");
        await engine.ScanAndPushAsync();
        await engine.ScanAndPushAsync();
        Assert.Equal(2, SentCount());

        Assert.Equal(1, await engine.Store.ReleaseDataHoldsAsync());
        await engine.ScanAndPushAsync();
        await engine.ScanAndPushAsync();
        Assert.Equal(3, SentCount());

        Assert.Equal(1, await new ManagerHoldRetry(db, engine.Scanner).RetryAsync(ManagerHoldRetryRequest.All()));
        await engine.ScanAndPushAsync();
        await engine.ScanAndPushAsync();
        Assert.Equal(4, SentCount());
        Assert.Equal(ManagerHoldKind.Rejected, db.Record(ManagerSyncEntityType.WorkItems, bad.Id).HoldKind);

        int SentCount() => engine.Api.Batches.Count(b => b.Contains(bad.Id));
    }

    [Fact]
    public async Task ReasonlessRejectionRetriesOnlyOnParentAck()
    {
        using var db = new ManagerSyncDb();
        var tree = db.AddTree("Shop", "https://github.com/o/shop.git", 1);
        var engine = new ManagerSyncTestEngine(db);
        await engine.ScanAndPushAsync();
        var start = engine.Api.Batches.Count;
        engine.Api.OnPutBatch = call => call.Contains(tree.Repo.Id) ? HoldScenario.Reasonless() : null;
        db.Write(context => context.Repos.Single().FolderName = "shop-2");
        await engine.ScanAndPushAsync();
        Assert.Equal(1, SentCount());
        Assert.Equal(ManagerHoldKind.Rejected, db.Record(ManagerSyncEntityType.Repos, tree.Repo.Id).HoldKind);

        // No parent acknowledged: never retried, however long it waits.
        for (var cycle = 0; cycle < 3; cycle++)
        {
            db.Clock.UtcNow += Later;
            await engine.ScanAndPushAsync();
        }

        Assert.Equal(1, SentCount());

        // Each new acknowledgment of its Project gives one retry, up to three sends in all.
        for (var round = 0; round < 4; round++)
        {
            db.Clock.UtcNow += Later;
            db.Write(context => context.Projects.Single().Name = $"Shop {round}");
            await engine.ScanAndPushAsync();
            db.Clock.UtcNow += Later;
            await engine.ScanAndPushAsync();
        }

        Assert.Equal(ManagerHoldRetryPolicy.MaxAttempts, SentCount());

        int SentCount() => engine.Api.Batches.Skip(start).Count(b => b.Contains(tree.Repo.Id));
    }

    [Fact]
    public async Task ServerErrorProbeBehaviourUnchanged()
    {
        using var db = new ManagerSyncDb();
        var items = Items(db, 40);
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

        var held = db.Record(ManagerSyncEntityType.WorkItems, bad.Id);
        Assert.Equal(ManagerSyncHoldReasons.ServerError, held.HeldReason);
        Assert.Equal(ManagerHoldKind.ServerError, held.HoldKind);

        poisoned = false;
        db.Clock.UtcNow += ManagerSyncHoldReasons.ServerErrorRetryAfter + TimeSpan.FromMinutes(1);
        await engine.ScanAndPushAsync();

        var row = db.Record(ManagerSyncEntityType.WorkItems, bad.Id);
        Assert.Null(row.HeldReason);
        Assert.Equal(ManagerHoldKind.None, row.HoldKind);
        Assert.Equal(row.Revision, row.AcknowledgedRevision);
    }

    private static List<WorkItem> Items(ManagerSyncDb db, int count)
    {
        var items = Enumerable.Range(1, count).Select(i => new WorkItem { Number = i, Name = $"Item {i}", DateCreated = ManagerSyncDb.Start }).ToList();
        db.Write(context => context.WorkItems.AddRange(items));
        return items;
    }
}
