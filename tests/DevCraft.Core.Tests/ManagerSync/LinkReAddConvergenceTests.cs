using System.Text.Json.Nodes;
using DevCraft.Core.Domain.ManagerSync;
using DevCraft.Core.ManagerSync.Api;
using DevCraft.Core.Workflow;

namespace DevCraft.Core.Tests.ManagerSync;

/// <summary>
/// TEST-067 (TASK-066, R14, AN-16): against a Manager that keeps (work item, project) unique including tombstones, a link
/// removed and added again converges with one source ID.
/// </summary>
public class LinkReAddConvergenceTests
{
    [Fact]
    public async Task RemoveSyncReAddConvergesWithOneSourceId()
    {
        using var db = new ManagerSyncDb();
        var (engine, manager, item, project) = Setup(db);
        await engine.ScanAndPushAsync();
        var original = db.Records().Single(r => r.EntityType == ManagerSyncEntityType.WorkItemProjects).SourceId;

        Links(db, w => w.Remove(item, project));
        await engine.ScanAndPushAsync();
        var tombstone = db.Record(ManagerSyncEntityType.WorkItemProjects, original);
        Assert.True(tombstone.Deleted);
        Assert.Equal(tombstone.Revision, tombstone.AcknowledgedRevision);

        Links(db, w => w.Add(item, project, writes: false));
        var outcome = await engine.ScanAndPushAsync();

        Assert.Null(outcome.Error);
        var live = db.Record(ManagerSyncEntityType.WorkItemProjects, original);
        Assert.False(live.Deleted);
        Assert.True(live.Revision > tombstone.Revision);
        Assert.Equal(live.Revision, live.AcknowledgedRevision);
        Assert.Single(db.Records(), r => r.EntityType == ManagerSyncEntityType.WorkItemProjects);
        Assert.Equal([original], manager.Values.Distinct());
        Assert.Empty(db.Held());
    }

    [Fact]
    public async Task RemoveAndReAddBetweenCyclesSendsNoTombstone()
    {
        using var db = new ManagerSyncDb();
        var (engine, manager, item, project) = Setup(db);
        await engine.ScanAndPushAsync();
        var original = db.Records().Single(r => r.EntityType == ManagerSyncEntityType.WorkItemProjects).SourceId;
        var before = engine.Api.Batches.Count;

        Links(db, w => w.Remove(item, project));
        Links(db, w => w.Add(item, project, writes: false));
        await engine.ScanAndPushAsync();

        Assert.DoesNotContain(engine.Api.Batches.Skip(before).SelectMany(b => b.Batch.Records), r => r.Deleted);
        Assert.False(db.Record(ManagerSyncEntityType.WorkItemProjects, original).Deleted);
        Assert.Single(db.Records(), r => r.EntityType == ManagerSyncEntityType.WorkItemProjects);
        Assert.Equal([original], manager.Values.Distinct());
    }

    private static (ManagerSyncTestEngine Engine, Dictionary<(string, string), Guid> Manager, Guid Item, Guid Project) Setup(ManagerSyncDb db)
    {
        var project = db.AddProject("Docs", "https://github.com/o/docs.git");
        var item = db.AddWorkItem(1, "Item");
        Links(db, w => w.Add(item.Id, project.Id, writes: false));
        var engine = new ManagerSyncTestEngine(db);
        // Manager's unique (work item, project) index covers soft-deleted rows too.
        var pairs = new Dictionary<(string, string), Guid>();
        engine.Api.OnPutBatch = call =>
        {
            if (call.Batch.EntityType != "work_item_projects")
            {
                return null;
            }

            foreach (var record in call.Batch.Records.Where(r => !r.Deleted))
            {
                var data = (JsonObject)record.Data!;
                var pair = (data["work_item_source_id"]!.GetValue<string>(), data["project_source_id"]!.GetValue<string>());
                if (pairs.TryGetValue(pair, out var existing) && existing != record.SourceId)
                {
                    return FakeManagerApi.Fail<ManagerSyncBatchResult>(ManagerSyncErrorKind.Validation, 422, "Duplicate entry for work item and project.");
                }

                pairs[pair] = record.SourceId;
            }

            return null;
        };
        return (engine, pairs, item.Id, project.Id);
    }

    private static void Links(ManagerSyncDb db, Func<WorkItemProjectWorkflow, WorkflowResult> change)
    {
        using var context = db.CreateDbContext();
        Assert.True(change(new WorkItemProjectWorkflow(context, new FakeClock())).Ok);
    }
}
