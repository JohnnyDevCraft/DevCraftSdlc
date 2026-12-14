using DevCraft.Core.Domain;
using DevCraft.Core.Domain.ManagerSync;
using DevCraft.Core.ManagerSync;
using DevCraft.Core.ManagerSync.Dtos;

namespace DevCraft.Core.Tests.ManagerSync;

/// <summary>TEST-083 to TEST-085: records Manager would reject are held with a reason and released when valid (R22, R25a).</summary>
public class ManagerSyncValidatorTests
{
    /// <summary>A remote over Manager's limit: a validator hold on the Project that its records inherit.</summary>
    internal static readonly string OverLongRemote = "https://github.com/o/" + new string('x', ManagerSyncLimits.RemoteRepoUrl);

    /// <summary>
    /// TASK-083 (WI-151 R16, R17): a local-only Project that is not opted in is excluded with everything under it, including
    /// a Work Item linked only to it. Nothing is held: excluded records are not "missing", they stay on this machine.
    /// </summary>
    [Fact]
    public async Task HoldsLocalOnlyProjectAndDependents()
    {
        using var db = new ManagerSyncDb();
        var local = db.AddTree("Local", remoteUrl: "", number: 1);
        var remote = db.AddTree("Remote", remoteUrl: "https://github.com/o/remote.git", number: 2);

        await db.Scanner().ScanAsync();

        var pending = await db.Outbox().PendingAsync();
        var pendingIds = pending.Select(r => r.Ref.SourceId).ToHashSet();
        Assert.DoesNotContain(local.Project.Id, pendingIds);
        Assert.All(local.Dependents, d => Assert.DoesNotContain(d.Id, pendingIds));
        Assert.DoesNotContain(local.WorkItem.Id, pendingIds);
        Assert.Contains(remote.Project.Id, pendingIds);
        Assert.All(remote.Dependents, d => Assert.Contains(d.Id, pendingIds));
        Assert.Contains(remote.WorkItem.Id, pendingIds);

        await using var context = db.CreateDbContext();
        var reader = new ManagerSyncReader(ManagerSyncGraph.Mapper());
        foreach (var record in pending.Where(r => r.Ref.EntityType == ManagerSyncEntityType.Projects))
        {
            var item = await reader.ReadOneAsync(context, record.Ref.EntityType, record.Ref.SourceId);
            Assert.False(string.IsNullOrWhiteSpace(((ProjectDto)item!.Dto).RemoteRepoUrl));
        }

        Assert.Empty(db.Held());
    }

    [Fact]
    public async Task ReleasesHeldRecordsWhenValid()
    {
        using var db = new ManagerSyncDb();
        var local = db.AddTree("Local", remoteUrl: OverLongRemote, number: 1);
        var scanner = db.Scanner();
        await scanner.ScanAsync();

        db.Write(context => context.Projects.Single(p => p.Id == local.Project.Id).RemoteRepoUrl = "https://github.com/o/local.git");
        var result = await scanner.ScanAsync();

        Assert.Equal(6, result.Released);
        Assert.Empty(db.Held());
        var pending = await db.Outbox().PendingAsync();
        Assert.Equal(local.Project.Id, pending[0].Ref.SourceId);
        var ranks = pending.Select(r => ManagerSyncEntityTypes.Rank(r.Ref.EntityType)).ToList();
        Assert.Equal(ranks.Order(), ranks);
        Assert.All(local.Dependents, d => Assert.Contains(pending, r => r.Ref.SourceId == d.Id));
    }

    [Fact]
    public async Task HoldsOverLimitRecords()
    {
        using var db = new ManagerSyncDb();
        var tree = db.AddTree("Shop", "https://github.com/o/shop.git", 1);
        db.Write(context => context.Repos.Single(r => r.Id == tree.Repo.Id).FolderName = new string('f', 300));

        await db.Scanner().ScanAsync();

        Assert.Equal("folder name exceeds 255 characters", db.Record(ManagerSyncEntityType.Repos, tree.Repo.Id).HeldReason);
        Assert.Null(db.Record(ManagerSyncEntityType.Projects, tree.Project.Id).HeldReason);
        Assert.StartsWith("Waits for a held repo", db.Record(ManagerSyncEntityType.Features, tree.Feature.Id).HeldReason);
    }

    [Theory]
    [MemberData(nameof(OverLimit))]
    public void ChecksManagerLimits(object dto, string expected)
    {
        Assert.Equal(expected, ManagerSyncValidator.CheckOwn(dto));
    }

    public static TheoryData<object, string> OverLimit()
    {
        var mapper = ManagerSyncGraph.Mapper();
        return new TheoryData<object, string>
        {
            { mapper.Map(new Project { Name = new string('n', 401), RemoteRepoUrl = "https://x/y" }), "name exceeds 400 characters" },
            { mapper.Map(new Project { Name = "", RemoteRepoUrl = "https://x/y" }), "name is required" },
            { mapper.Map(new Project { Name = "P", RemoteRepoUrl = "  " }), ManagerSyncValidator.RemoteUrlRequired },
            { mapper.Map(new Project { Name = "P", RemoteRepoUrl = "https://x/" + new string('u', 2048) }), "remote repo url exceeds 2048 characters" },
            { mapper.Map(new RepoGroup { Name = new string('g', 256) }), "name exceeds 255 characters" },
            { mapper.Map(new WorkItem { Name = "W", ExternalId = new string('e', 256) }), "external id exceeds 255 characters" },
            { mapper.Map(new Feature { Name = "F", Branch = new string('b', 513) }), "branch exceeds 512 characters" },
            { mapper.Map(new FeatureDoc { Contents = new string('é', (ManagerSyncLimits.MaxDocumentBytes / 2) + 1) }), "contents exceeds 5242880 bytes" },
        };
    }

    [Fact]
    public void AcceptsValidRecordsAndCountsCharactersNotUtf16Units()
    {
        var mapper = ManagerSyncGraph.Mapper();
        var graph = new ManagerSyncGraph();
        var emoji = string.Concat(Enumerable.Repeat("\U0001F600", 255));

        Assert.Null(ManagerSyncValidator.CheckOwn(mapper.Map(graph.Project)));
        Assert.Null(ManagerSyncValidator.CheckOwn(mapper.Map(graph.Log)));
        Assert.Null(ManagerSyncValidator.CheckOwn(mapper.Map(new RepoGroup { Name = emoji })));
    }
}
