using DevCraft.Core.Domain.ManagerSync;
using DevCraft.Core.ManagerSync;

namespace DevCraft.Core.Tests.ManagerSync.Holds;

/// <summary>TEST-060 (TASK-055, R11, R24): a resend gives acknowledged records a new revision so the normal push restores them.</summary>
public class ManagerResendTests
{
    [Fact]
    public async Task ResendRestoresAcknowledgedButMissingRecord()
    {
        using var db = new ManagerSyncDb();
        var shop = db.AddTree("Shop", "https://github.com/o/shop.git", 1);
        var other = db.AddTree("Other", "https://github.com/o/other.git", 2);
        var engine = new ManagerSyncTestEngine(db);
        await engine.ScanAndPushAsync();
        var before = db.Records().ToDictionary(r => r.SourceId);
        var resend = new ManagerResend(db, engine.Scanner);

        // By ID: Manager lost one Feature.
        Assert.Equal(1, await resend.ResendAsync(new ManagerResendRequest([new ManagerSyncRef(ManagerSyncEntityType.Features, other.Feature.Id)])));
        var sent = await PushAsync(engine);
        Assert.Equal([other.Feature.Id], sent);

        // By Project: Shop and every record under it (Repo, link, Feature, document, log).
        Assert.Equal(6, await resend.ResendAsync(new ManagerResendRequest(ProjectId: shop.Project.Id)));
        sent = await PushAsync(engine);
        Assert.Equal(6, sent.Count);
        Assert.Contains(shop.Project.Id, sent);
        Assert.Contains(shop.Log.Id, sent);
        Assert.DoesNotContain(other.Project.Id, sent);

        // By entity type, skipping an excluded record.
        db.Write(context => context.ManagerSyncRecords.Single(r => r.SourceId == other.WorkItem.Id).Excluded = true);
        Assert.Equal(1, await resend.ResendAsync(new ManagerResendRequest(EntityType: ManagerSyncEntityType.WorkItems)));
        sent = await PushAsync(engine);
        Assert.Equal([shop.WorkItem.Id], sent);

        var after = db.Records();
        Assert.Equal(before.Keys.Order(), after.Select(r => r.SourceId).Order());
        Assert.All(after.Where(r => r.SourceId != other.WorkItem.Id && r.SourceId != other.Project.Id && r.SourceId != other.Repo.Id
                                    && r.SourceId != other.Link.Id && r.SourceId != other.Doc.Id && r.SourceId != other.Log.Id),
            r => Assert.True(r.Revision > before[r.SourceId].Revision));
        Assert.All(after, r => Assert.Equal(before[r.SourceId].DtoHash, r.DtoHash));
        Assert.All(after.Where(r => !r.Excluded), r => Assert.Equal(r.Revision, r.AcknowledgedRevision));
        Assert.All(engine.Api.SessionRequests, r => Assert.Equal(ManagerSyncTestEngine.Epoch, r.SourceEpoch));
    }

    [Fact]
    public async Task ResendSkipsRecordsNeverAcknowledgedOrDeleted()
    {
        using var db = new ManagerSyncDb();
        var shop = db.AddTree("Shop", "https://github.com/o/shop.git", 1);
        var engine = new ManagerSyncTestEngine(db);
        await engine.Scanner.ScanAsync();

        Assert.Equal(0, await new ManagerResend(db, engine.Scanner).ResendAsync(new ManagerResendRequest(ProjectId: shop.Project.Id)));
    }

    private static async Task<List<Guid>> PushAsync(ManagerSyncTestEngine engine)
    {
        var before = engine.Api.Batches.Count;
        await engine.ScanAndPushAsync();
        return [.. engine.Api.Batches.Skip(before).Where(b => b.Processed).SelectMany(b => b.Batch.Records).Select(r => r.SourceId)];
    }
}
