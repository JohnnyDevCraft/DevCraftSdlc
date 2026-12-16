using DevCraft.Core.Automation;
using DevCraft.Core.Domain.ManagerSync;
using DevCraft.Core.Git;

namespace DevCraft.Core.Tests.ManagerSync;

/// <summary>
/// A filled remote releases the Project and every dependent in the next cycle, with no edit, no new identity and no
/// duplicate (WI-151 R8, R24, TEST-030 to TEST-032). This is the ShipSimV2 recovery path: its rows were tracked before
/// this change and held for the missing remote; after the upgrade they are excluded (R16) until the remote is filled.
/// </summary>
public sealed class RemoteRefreshReleaseTests
{
    [Fact]
    public async Task FilledRemoteReleasesProjectAndDescendants()
    {
        using var db = new ManagerSyncDb();
        var engine = new ManagerSyncTestEngine(db);
        var tree = await LegacyAsync(db, engine);
        await engine.ScanAndPushAsync();
        Assert.Empty(engine.Api.Batches);
        Assert.True(db.Record(ManagerSyncEntityType.Projects, tree.Project.Id).Excluded);
        Assert.All(tree.Dependents, d => Assert.True(db.Record(d.Type, d.Id).Excluded));
        var before = engine.Api.Batches.Count;

        Refresh(db, tree);
        await engine.ScanAndPushAsync();

        var sent = engine.Api.Batches.Skip(before).ToList();
        Assert.Equal("projects", sent[0].Batch.EntityType);
        var ids = sent.SelectMany(b => b.Batch.Records).Select(r => r.SourceId).ToList();
        Assert.Single(ids, id => id == tree.Project.Id);
        Assert.All(tree.Dependents, d => Assert.Single(ids, id => id == d.Id));
        Assert.Empty(db.Held());
        Assert.All(db.Records(), r => Assert.Equal(r.Revision, r.AcknowledgedRevision));
    }

    [Fact]
    public async Task RecoveryKeepsIdsAndCreatesNoDuplicates()
    {
        using var db = new ManagerSyncDb();
        var engine = new ManagerSyncTestEngine(db);
        var tree = await LegacyAsync(db, engine);
        await engine.ScanAndPushAsync();

        Refresh(db, tree);
        await engine.ScanAndPushAsync();
        var epoch = engine.Api.SessionRequests[^1].SourceEpoch;
        var afterRecovery = engine.Api.Batches.Count;
        await engine.ScanAndPushAsync();

        Assert.Equal(afterRecovery, engine.Api.Batches.Count);
        var sentIds = engine.Api.ProcessedRecords.Select(r => r.SourceId).ToList();
        Assert.Equal(sentIds.Count, sentIds.Distinct().Count());
        Assert.Contains(tree.Feature.Id, sentIds);
        using var context = db.CreateDbContext();
        Assert.Equal(tree.Feature.Id, context.Features.Single().Id);
        Assert.All(engine.Api.SessionRequests, s => Assert.Equal(epoch, s.SourceEpoch));
        Assert.Single(engine.Api.Contexts.Select(c => c.InstallationKey).Distinct());
    }

    [Fact]
    public async Task UnchangedDependentsGetNoNewRevisionFromRelease()
    {
        using var db = new ManagerSyncDb();
        var engine = new ManagerSyncTestEngine(db);
        var tree = await LegacyAsync(db, engine);
        await engine.ScanAndPushAsync();
        var held = tree.Dependents.ToDictionary(d => d.Id, d => db.Record(d.Type, d.Id).Revision);
        var projectRevision = db.Record(ManagerSyncEntityType.Projects, tree.Project.Id).Revision;

        Refresh(db, tree);
        await engine.ScanAndPushAsync();

        Assert.All(tree.Dependents, d => Assert.Equal(held[d.Id], db.Record(d.Type, d.Id).Revision));
        Assert.True(db.Record(ManagerSyncEntityType.Projects, tree.Project.Id).Revision > projectRevision);
    }

    /// <summary>
    /// ShipSimV2 as it is on the affected Mac: every record already has a sync row (scanned before this change, never
    /// acknowledged), and the Project has no remote.
    /// </summary>
    private static async Task<ProjectTree> LegacyAsync(ManagerSyncDb db, ManagerSyncTestEngine engine)
    {
        var tree = db.AddTree("ShipSimV2", "https://placeholder.invalid/shipsim.git", 1);
        await engine.Scanner.ScanAsync();
        db.Write(context => context.Projects.Single().RemoteRepoUrl = "");
        return tree;
    }

    private static void Refresh(ManagerSyncDb db, ProjectTree tree)
    {
        using var context = db.CreateDbContext();
        var git = new FakeLocalGit();
        git.Origins[WorkingCopyAllocator.PathOf(context.Repos.Single(r => r.Id == tree.Repo.Id))] = OriginResult.Found("https://github.com/JohnnyDevCraft/ShipSimV2.git");
        var outcome = new ProjectRemoteRefresher(context, git).Refresh(context.Projects.Single(p => p.Id == tree.Project.Id));
        context.SaveChanges();
        Assert.Equal(RemoteRefreshOutcomeKind.Fill, outcome.Kind);
    }
}
