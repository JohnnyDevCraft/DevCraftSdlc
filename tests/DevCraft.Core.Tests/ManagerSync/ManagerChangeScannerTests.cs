using DevCraft.Core.Domain;
using DevCraft.Core.Domain.ManagerSync;

namespace DevCraft.Core.Tests.ManagerSync;

/// <summary>TEST-086 to TEST-090a: every create, change and delete is found and given a durable, rising revision (R19 to R21).</summary>
public class ManagerChangeScannerTests
{
    [Fact]
    public async Task DetectsCreateChangeDelete()
    {
        using var db = new ManagerSyncDb();
        var tree = db.AddTree("Shop", "https://github.com/o/shop.git", 1);
        var scanner = db.Scanner();

        var first = await scanner.ScanAsync();

        Assert.Equal(7, first.Created);
        var before = db.Records().ToDictionary(r => r.SourceId);
        var highest = before.Values.Max(r => r.Revision);
        Assert.Equal(7, before.Values.Select(r => r.Revision).Distinct().Count());

        db.Write(context => context.Projects.Single(p => p.Id == tree.Project.Id).Name = "Shop 2");
        var added = db.AddWorkItem(2, "New work");
        db.Write(context => context.FeatureLogs.Remove(context.FeatureLogs.Single(l => l.Id == tree.Log.Id)));
        var second = await scanner.ScanAsync();

        Assert.Equal((1, 1, 1, 5), (second.Created, second.Changed, second.Deleted, second.Unchanged));
        var after = db.Records().ToDictionary(r => r.SourceId);
        Assert.True(after[tree.Project.Id].Revision > highest);
        Assert.True(after[added.Id].Revision > highest);
        Assert.True(after[tree.Log.Id].Revision > highest);
        Assert.True(after[tree.Log.Id].Deleted);
        Assert.Equal(db.Clock.UtcNow, after[tree.Log.Id].DeletedAt);
        foreach (var id in new[] { tree.WorkItem.Id, tree.Repo.Id, tree.Link.Id, tree.Feature.Id, tree.Doc.Id })
        {
            Assert.Equal(before[id].Revision, after[id].Revision);
        }

        var third = await scanner.ScanAsync();
        Assert.Equal((0, 0, 0), (third.Created, third.Changed, third.Deleted));
        Assert.Equal(after.Values.Max(r => r.Revision), db.Counter());
    }

    [Fact]
    public async Task ReappearedRecordGetsANewRevision()
    {
        using var db = new ManagerSyncDb();
        var project = db.AddProject();
        var scanner = db.Scanner();
        await scanner.ScanAsync();
        db.Sql($"DELETE FROM Projects WHERE Id = {project.Id}");
        await scanner.ScanAsync();
        var tombstone = db.Record(ManagerSyncEntityType.Projects, project.Id);

        db.Write(context => context.Projects.Add(new Project { Id = project.Id, Name = "Shop", RemoteRepoUrl = "https://github.com/o/shop.git", Architecture = "arch" }));
        await scanner.ScanAsync();

        var back = db.Record(ManagerSyncEntityType.Projects, project.Id);
        Assert.False(back.Deleted);
        Assert.Null(back.DeletedAt);
        Assert.True(back.Revision > tombstone.Revision);
    }

    [Fact]
    public async Task DetectsCascadeAndSetNull()
    {
        using var db = new ManagerSyncDb();
        var doomed = db.AddProject("Doomed");
        var group = new RepoGroup { Name = "Copies", Path = "/tmp/copies" };
        var cascaded = new Repo { ProjectId = doomed.Id, FolderName = "doomed-1" };
        var kept = db.AddProject("Kept");
        var grouped = new Repo { ProjectId = kept.Id, FolderName = "kept-1", RepoGroupId = group.Id };
        db.Write(context =>
        {
            context.RepoGroups.Add(group);
            context.Repos.AddRange(cascaded, grouped);
        });
        var scanner = db.Scanner();
        await scanner.ScanAsync();
        var groupedBefore = db.Record(ManagerSyncEntityType.Repos, grouped.Id).Revision;

        Assert.Equal(1, db.Sql($"DELETE FROM Projects WHERE Id = {doomed.Id}"));
        Assert.Equal(1, db.Sql($"DELETE FROM RepoGroups WHERE Id = {group.Id}"));
        var result = await scanner.ScanAsync();

        Assert.True(db.Record(ManagerSyncEntityType.Repos, cascaded.Id).Deleted);
        Assert.True(db.Record(ManagerSyncEntityType.Projects, doomed.Id).Deleted);
        Assert.True(db.Record(ManagerSyncEntityType.RepoGroups, group.Id).Deleted);
        Assert.True(db.Record(ManagerSyncEntityType.Repos, grouped.Id).Revision > groupedBefore);
        Assert.False(db.Record(ManagerSyncEntityType.Repos, grouped.Id).Deleted);
        Assert.Equal((3, 1), (result.Deleted, result.Changed));
    }

    [Fact]
    public async Task DetectsOutsideWrites()
    {
        using var db = new ManagerSyncDb();
        var item = db.AddWorkItem(7, "Before");
        var scanner = db.Scanner();
        await scanner.ScanAsync();
        var before = db.Record(ManagerSyncEntityType.WorkItems, item.Id).Revision;

        using (var outside = db.CreateDbContext())
        {
            outside.WorkItems.Single(w => w.Id == item.Id).Name = "Written by migrate";
            outside.SaveChanges();
        }

        db.Sql($"UPDATE WorkItems SET Description = 'raw sql' WHERE Id = {item.Id}");
        var result = await scanner.ScanAsync();

        Assert.Equal(1, result.Changed);
        Assert.True(db.Record(ManagerSyncEntityType.WorkItems, item.Id).Revision > before);
    }

    [Fact]
    public async Task ExcludedFieldChangeIsNotAChange()
    {
        using var db = new ManagerSyncDb();
        var tree = db.AddTree("Shop", "https://github.com/o/shop.git", 1);
        var scanner = db.Scanner();
        await scanner.ScanAsync();
        var item = db.Record(ManagerSyncEntityType.WorkItems, tree.WorkItem.Id);
        var doc = db.Record(ManagerSyncEntityType.FeatureDocs, tree.Doc.Id);

        db.Write(context =>
        {
            var work = context.WorkItems.Single(w => w.Id == tree.WorkItem.Id);
            work.Dossier = "a new dossier";
            work.InitPlan = "{\"plan\":1}";
            context.FeatureLogs.Single(l => l.Id == tree.Log.Id).AgentProcessId = "999";
        });
        var quiet = await scanner.ScanAsync();

        Assert.Equal(item.Revision, db.Record(ManagerSyncEntityType.WorkItems, tree.WorkItem.Id).Revision);
        Assert.Equal(0, quiet.Changed);

        db.Write(context => context.FeatureDocs.Single(d => d.Id == tree.Doc.Id).Contents = "new body");
        var loud = await scanner.ScanAsync();

        Assert.Equal(1, loud.Changed);
        Assert.True(db.Record(ManagerSyncEntityType.FeatureDocs, tree.Doc.Id).Revision > doc.Revision);
    }

    [Fact]
    public async Task RevisionsSurviveRestart()
    {
        using var db = new ManagerSyncDb();
        db.AddTree("Shop", "https://github.com/o/shop.git", 1);
        await db.Scanner().ScanAsync();
        var highest = db.Counter();

        var added = db.AddProject("Later");
        await db.Scanner().ScanAsync();

        Assert.Equal(highest + 1, db.Record(ManagerSyncEntityType.Projects, added.Id).Revision);
        Assert.Equal(highest + 1, db.Counter());
    }

    [Fact]
    public async Task ScanOneMatchesFullScan()
    {
        using var db = new ManagerSyncDb();
        var tree = db.AddTree("Shop", "https://github.com/o/shop.git", 1);
        var scanner = db.Scanner();
        await scanner.ScanAsync();
        var before = db.Record(ManagerSyncEntityType.Features, tree.Feature.Id);
        var counter = db.Counter();

        db.Write(context => context.Features.Single(f => f.Id == tree.Feature.Id).Status = FeatureStatus.Research);
        var single = await scanner.ScanOneAsync(ManagerSyncEntityType.Features, tree.Feature.Id);

        Assert.NotNull(single);
        Assert.Equal(counter + 1, single.Revision);
        Assert.True(single.Revision > before.Revision);
        Assert.NotEqual(before.DtoHash, single.DtoHash);

        var full = await scanner.ScanAsync();

        Assert.Equal(0, full.Changed);
        var after = db.Record(ManagerSyncEntityType.Features, tree.Feature.Id);
        Assert.Equal(single.Revision, after.Revision);
        Assert.Equal(single.DtoHash, after.DtoHash);

        var again = await scanner.ScanOneAsync(ManagerSyncEntityType.Features, tree.Feature.Id);
        Assert.Equal(single.Revision, again!.Revision);
    }

    [Fact]
    public async Task ScanOneCreatesAndTombstones()
    {
        using var db = new ManagerSyncDb();
        var scanner = db.Scanner();
        var project = db.AddProject();

        var created = await scanner.ScanOneAsync(ManagerSyncEntityType.Projects, project.Id);
        db.Sql($"DELETE FROM Projects WHERE Id = {project.Id}");
        var gone = await scanner.ScanOneAsync(ManagerSyncEntityType.Projects, project.Id);

        Assert.Equal(1, created!.Revision);
        Assert.True(gone!.Deleted);
        Assert.Equal(2, gone.Revision);
        Assert.Null(await scanner.ScanOneAsync(ManagerSyncEntityType.Projects, Guid.NewGuid()));
    }

    [Fact]
    public async Task ScanOneInheritsAStoredParentHold()
    {
        using var db = new ManagerSyncDb();
        var tree = db.AddTree("Local", ManagerSyncValidatorTests.OverLongRemote, 1);
        var scanner = db.Scanner();
        await scanner.ScanAsync();

        db.Write(context => context.Features.Single(f => f.Id == tree.Feature.Id).Name = "Renamed");
        var single = await scanner.ScanOneAsync(ManagerSyncEntityType.Features, tree.Feature.Id);

        Assert.StartsWith("Waits for a held project: remote repo url exceeds", single!.HeldReason, StringComparison.Ordinal);
    }
}
