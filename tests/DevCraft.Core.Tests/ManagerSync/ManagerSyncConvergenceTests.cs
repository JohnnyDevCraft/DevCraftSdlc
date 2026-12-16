using DevCraft.Core.Domain;
using DevCraft.Core.Domain.ManagerSync;
using DevCraft.Core.ManagerSync;
using DevCraft.Core.ManagerSync.Api;

namespace DevCraft.Core.Tests.ManagerSync;

/// <summary>
/// TEST-120 to TEST-124 (WI-151 TASK-124): whatever happens on the way (first sync, edits, a lost answer, more than one
/// batch, an edit during a push, a restart mid-cycle), the records the fake Manager holds live end up exactly the eligible
/// local records at their current revision, with no duplicate and nothing excluded.
/// </summary>
public sealed class ManagerSyncConvergenceTests
{
    [Fact]
    public async Task ConvergesFromInitialSync()
    {
        using var db = new ManagerSyncDb();
        db.AddTree("Shop", "https://github.com/o/shop.git", 1);
        db.AddTree("Blog", "https://github.com/o/blog.git", 2);
        var local = db.AddTree("Local", "", 3);
        var manager = new ManagerStore();
        var engine = new ManagerSyncTestEngine(db);
        engine.Api.OnPutBatch = manager.Accept;

        await ConvergeAsync(engine);

        manager.AssertMatches(db);
        Assert.DoesNotContain(local.Project.Id, manager.Ids);
        Assert.DoesNotContain(local.WorkItem.Id, manager.Ids);
        Assert.All(local.Dependents, d => Assert.DoesNotContain(d.Id, manager.Ids));
    }

    [Fact]
    public async Task ConvergesIncrementallyAndOnRepeatedBatch()
    {
        using var db = new ManagerSyncDb();
        var tree = db.AddTree("Shop", "https://github.com/o/shop.git", 1);
        var manager = new ManagerStore();
        var engine = new ManagerSyncTestEngine(db);
        engine.Api.OnPutBatch = manager.Accept;
        await ConvergeAsync(engine);

        db.Write(context =>
        {
            context.FeatureDocs.Single(d => d.Id == tree.Doc.Id).Contents = "second draft";
            context.Features.Single(f => f.Id == tree.Feature.Id).Name = "Renamed";
        });
        // Manager stores the batch but the answer is lost: the next cycle sends the same revisions again.
        var lost = true;
        engine.Api.OnPutBatch = call =>
        {
            manager.Accept(call);
            if (!lost)
            {
                return null;
            }

            lost = false;
            return FakeManagerApi.Fail<ManagerSyncBatchResult>(ManagerSyncErrorKind.ServerFailure, 503, "Manager failed with HTTP 503; sync will retry later.");
        };
        await ConvergeAsync(engine);

        manager.AssertMatches(db);
        Assert.True(manager.Repeated > 0);
    }

    [Fact]
    public async Task ConvergesWithMoreThan500Rows()
    {
        using var db = new ManagerSyncDb();
        var tree = db.AddTree("Shop", "https://github.com/o/shop.git", 1);
        db.Write(context => context.FeatureLogs.AddRange(Enumerable.Range(0, 1_243).Select(i => new FeatureLog
        {
            FeatureId = tree.Feature.Id, Type = LogType.Comment, Status = FeatureStatus.Discovery, Content = $"log {i}", LogDate = ManagerSyncDb.Start.AddMinutes(i),
        })));
        var manager = new ManagerStore();
        var engine = new ManagerSyncTestEngine(db);
        engine.Api.OnPutBatch = manager.Accept;

        await ConvergeAsync(engine);

        Assert.Equal(1_250, db.Records().Count);
        Assert.All(engine.Api.Batches, b => Assert.True(b.Batch.Records.Count <= ManagerBatchBuilder.DefaultMaxRecords));
        Assert.True(engine.Api.Batches.Count(b => b.Batch.EntityType == "feature_logs") >= 3);
        manager.AssertMatches(db);
        Assert.All(db.Records(), r => Assert.Equal(r.Revision, r.AcknowledgedRevision));
    }

    [Fact]
    public async Task ConvergesWithConcurrentEdit()
    {
        using var db = new ManagerSyncDb();
        var tree = db.AddTree("Shop", "https://github.com/o/shop.git", 1);
        var manager = new ManagerStore();
        var engine = new ManagerSyncTestEngine(db);
        engine.Api.OnPutBatch = manager.Accept;
        await ConvergeAsync(engine);

        // Edited after the scan and before a Full push: left out, so the session is Partial.
        await engine.Scanner.ScanAsync();
        db.Write(context => context.FeatureDocs.Single(d => d.Id == tree.Doc.Id).Contents = "edited between scan and push");
        await engine.Pusher.PushAsync(new ManagerPushRequest(ManagerSyncTestEngine.Context, ManagerSyncTestEngine.Context.Origin.ToString(), ManagerSyncTestEngine.Epoch, [ManagerSyncCapabilities.SafeFullSync], true, Reconcile: true));
        Assert.Equal(ManagerSyncSessionStatus.Partial, engine.Api.Completions[^1].Completion.Status);

        // Edited while a batch is on the wire: acknowledged at the revision sent, then sent again at the new one.
        var edited = false;
        engine.Api.OnPutBatch = call =>
        {
            manager.Accept(call);
            if (!edited)
            {
                edited = true;
                db.Write(context => context.Features.Single(f => f.Id == tree.Feature.Id).Name = "Edited during push");
            }

            return null;
        };
        await ConvergeAsync(engine);

        manager.AssertMatches(db);
    }

    [Fact]
    public async Task ConvergesAfterRestart()
    {
        using var db = new ManagerSyncDb();
        db.AddTree("Shop", "https://github.com/o/shop.git", 1);
        db.AddTree("Blog", "https://github.com/o/blog.git", 2);
        var manager = new ManagerStore();
        var first = new ManagerSyncCycleHarness(db);
        await first.ConnectAsync();
        using var stop = new CancellationTokenSource();
        first.Api.OnPutBatch = call =>
        {
            manager.Accept(call);
            if (first.Api.Batches.Count == 1)
            {
                // Manager processed the batch; the service stops before it records the acknowledgment.
                stop.Cancel();
            }

            return null;
        };
        try
        {
            await first.Cycle.RunAsync(false, stop.Token);
        }
        catch (OperationCanceledException)
        {
        }

        Assert.Contains(db.Records(), r => r.AcknowledgedRevision != r.Revision);
        var second = new ManagerSyncCycleHarness(db, first.Api);
        first.Api.OnPutBatch = manager.Accept;
        for (var i = 0; i < 3 && db.Records().Any(r => r.AcknowledgedRevision != r.Revision); i++)
        {
            await second.RunAsync();
        }

        manager.AssertMatches(db);
        Assert.Single(first.Api.SessionRequests.Select(s => s.SourceEpoch).Distinct());
        Assert.Equal(db.Records().Count, db.Records().Select(r => (r.EntityType, r.SourceId)).Distinct().Count());
    }

    private static async Task ConvergeAsync(ManagerSyncTestEngine engine)
    {
        for (var i = 0; i < 4; i++)
        {
            await engine.ScanAndPushAsync();
        }
    }

    /// <summary>What a Manager that applies every received batch would hold: live records by type and ID, at their revision.</summary>
    private sealed class ManagerStore
    {
        private readonly Dictionary<(string Type, Guid Id), long> _live = [];
        private readonly HashSet<(string Type, Guid Id, long Revision)> _seen = [];

        public int Repeated { get; private set; }

        public IEnumerable<Guid> Ids => _live.Keys.Select(k => k.Id);

        public ManagerSyncResult<ManagerSyncBatchResult>? Accept(FakeManagerBatchCall call)
        {
            foreach (var record in call.Batch.Records)
            {
                var key = (call.Batch.EntityType, record.SourceId);
                if (!_seen.Add((key.EntityType, key.SourceId, record.SourceRevision)))
                {
                    Repeated++;
                }

                if (record.Deleted)
                {
                    _live.Remove(key);
                }
                else if (!_live.TryGetValue(key, out var stored) || stored < record.SourceRevision)
                {
                    _live[key] = record.SourceRevision;
                }
            }

            return null;
        }

        /// <summary>Manager's live set equals the eligible local records, each at its current revision.</summary>
        public void AssertMatches(ManagerSyncDb db)
        {
            var eligible = db.Records()
                .Where(r => !r.Deleted && !r.Excluded && r.HeldReason == null)
                .ToDictionary(r => (ManagerSyncEntityTypes.WireName(r.EntityType), r.SourceId), r => r.Revision);
            Assert.Equal(eligible.OrderBy(e => e.Key.SourceId).ToList(), _live.OrderBy(e => e.Key.Id).Select(e => new KeyValuePair<(string, Guid), long>((e.Key.Type, e.Key.Id), e.Value)).ToList());
        }
    }
}
