using DevCraft.Core.Domain.ManagerSync;
using DevCraft.Core.ManagerSync;

namespace DevCraft.Core.Tests.ManagerSync;

/// <summary>
/// The record updates used by the sync engine: acknowledge and hold (R22, R23). Pending records are read through
/// <see cref="ManagerOutbox"/>, the query production uses.
/// </summary>
public class ManagerSyncRecordStoreTests
{
    [Fact]
    public async Task AcknowledgedRecordsAreNoLongerPending()
    {
        using var db = new ManagerSyncDb();
        var tree = db.AddTree("Shop", "https://github.com/o/shop.git", 1);
        await db.Scanner().ScanAsync();
        var project = db.Record(ManagerSyncEntityType.Projects, tree.Project.Id);

        Assert.True(await db.AcknowledgeAsync(ManagerSyncEntityType.Projects, tree.Project.Id, project.Revision));

        var pending = await db.Outbox().PendingAsync();
        Assert.DoesNotContain(pending, r => r.Ref.SourceId == tree.Project.Id);
        Assert.Equal(6, pending.Count);
    }

    [Fact]
    public async Task AnOlderAcknowledgementLeavesANewerRevisionPending()
    {
        using var db = new ManagerSyncDb();
        var project = db.AddProject();
        var scanner = db.Scanner();
        await scanner.ScanAsync();
        var sent = db.Record(ManagerSyncEntityType.Projects, project.Id).Revision;
        db.Write(context => context.Projects.Single().Name = "Changed while sending");
        await scanner.ScanAsync();

        await db.AcknowledgeAsync(ManagerSyncEntityType.Projects, project.Id, sent);

        var record = Assert.Single(await db.Outbox().PendingAsync());
        Assert.True(record.Revision > sent);
        Assert.Equal(sent, db.Record(ManagerSyncEntityType.Projects, project.Id).AcknowledgedRevision);
        Assert.False(await db.AcknowledgeAsync(ManagerSyncEntityType.Projects, project.Id, sent - 1));
        Assert.Equal(sent, db.Record(ManagerSyncEntityType.Projects, project.Id).AcknowledgedRevision);
    }

    [Fact]
    public async Task ServerHoldLastsUntilTheRecordChanges()
    {
        using var db = new ManagerSyncDb();
        var tree = db.AddTree("Shop", "https://github.com/o/shop.git", 1);
        var scanner = db.Scanner();
        await scanner.ScanAsync();
        const string Reason = "Manager server error on this record (WI-129)";

        Assert.True(await db.Store().SetHeldAsync(ManagerSyncEntityType.WorkItems, tree.WorkItem.Id, Reason));
        await scanner.ScanAsync();

        Assert.Equal(Reason, db.Record(ManagerSyncEntityType.WorkItems, tree.WorkItem.Id).HeldReason);
        Assert.StartsWith("Waits for a held work item", db.Record(ManagerSyncEntityType.Features, tree.Feature.Id).HeldReason);
        Assert.Contains(db.Held(), r => r.SourceId == tree.WorkItem.Id);
        Assert.DoesNotContain(await db.Outbox().PendingAsync(), r => r.Ref.SourceId == tree.WorkItem.Id);

        db.Write(context => context.WorkItems.Single().Name = "Fixed");
        await scanner.ScanAsync();

        Assert.Null(db.Record(ManagerSyncEntityType.WorkItems, tree.WorkItem.Id).HeldReason);
        Assert.Null(db.Record(ManagerSyncEntityType.Features, tree.Feature.Id).HeldReason);
    }

    [Fact]
    public async Task UnknownRecordsReportFalse()
    {
        using var db = new ManagerSyncDb();

        Assert.False(await db.AcknowledgeAsync(ManagerSyncEntityType.Projects, Guid.NewGuid(), 1));
        Assert.False(await db.Store().SetHeldAsync(ManagerSyncEntityType.Projects, Guid.NewGuid(), "x"));
    }
}
