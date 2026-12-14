using System.Text.Json.Nodes;
using DevCraft.Core.Domain;
using DevCraft.Core.Domain.ManagerSync;
using DevCraft.Core.ManagerSync;
using DevCraft.Core.ManagerSync.Dtos;
using static DevCraft.Core.Tests.ManagerSync.LocalOnly.LocalOnlyScenario;

namespace DevCraft.Core.Tests.ManagerSync.LocalOnly;

/// <summary>
/// TEST-078 to TEST-088 (TASK-078 to TASK-083, R15 to R18, R25): a local-only Project and everything under it stay on this
/// machine unless the operator opts it in, and opting out never sends a deletion.
/// </summary>
public class LocalOnlyExclusionTests
{
    [Fact]
    public async Task ExcludedProjectTreeNeverInPayload()
    {
        using var db = new ManagerSyncDb();
        var local = db.AddTree("Local", "", 1);
        var remote = db.AddTree("Remote", "https://github.com/o/remote.git", 2);
        var engine = new ManagerSyncTestEngine(db);

        for (var cycle = 0; cycle < 3; cycle++)
        {
            await engine.ScanAndPushAsync();
        }

        var sent = Sent(engine);
        Assert.All(Ids(local), id => Assert.DoesNotContain(sent, r => r.SourceId == id));
        Assert.DoesNotContain(sent, r => r.Data?.ToJsonString().Contains("Local", StringComparison.Ordinal) == true);
        Assert.All(Ids(remote), id => Assert.Contains(sent, r => r.SourceId == id));
        // A record never tracked while excluded gets no row at all, so nothing can ever send or tombstone it.
        Assert.All(Ids(local), id => Assert.DoesNotContain(db.Records(), r => r.SourceId == id));
        Assert.Empty(db.Held());
    }

    [Fact]
    public async Task WorkItemWithEligibleLinkOrNoLinksStillSyncs()
    {
        using var db = new ManagerSyncDb();
        var local = db.AddTree("Local", "", 1);
        var remote = db.AddProject("Remote", "https://github.com/o/remote.git");
        var shared = db.AddWorkItem(2, "Shared");
        var lonely = db.AddWorkItem(3, "Lonely");
        db.Write(context =>
        {
            context.WorkItemProjects.Add(new WorkItemProject { WorkItemId = shared.Id, ProjectId = local.Project.Id });
            context.WorkItemProjects.Add(new WorkItemProject { WorkItemId = shared.Id, ProjectId = remote.Id });
        });
        var engine = new ManagerSyncTestEngine(db);

        await engine.ScanAndPushAsync();

        var sent = Sent(engine);
        Assert.Contains(sent, r => r.SourceId == shared.Id);
        Assert.Contains(sent, r => r.SourceId == lonely.Id);
        Assert.DoesNotContain(sent, r => r.SourceId == local.WorkItem.Id);
    }

    [Fact]
    public async Task WorkItemWithFeatureOnEligibleProjectStaysEligible()
    {
        using var db = new ManagerSyncDb();
        var local = db.AddTree("Local", "", 1);
        var remote = db.AddProject("Remote", "https://github.com/o/remote.git");
        var feature = new Feature
        {
            Name = "Remote feature",
            ProjectId = remote.Id,
            WorkItemId = local.WorkItem.Id,
            StartDate = ManagerSyncDb.Start,
            StatusChangedAt = ManagerSyncDb.Start,
        };
        db.Write(context => context.Features.Add(feature));
        var engine = new ManagerSyncTestEngine(db);

        await engine.ScanAndPushAsync();

        var order = engine.Api.Batches.Select(b => b.Batch.EntityType).ToList();
        Assert.Contains(Sent(engine), r => r.SourceId == local.WorkItem.Id);
        Assert.Contains(Sent(engine), r => r.SourceId == feature.Id);
        Assert.True(order.IndexOf("work_items") < order.IndexOf("features"));
        Assert.DoesNotContain(Sent(engine), r => r.SourceId == local.Link.Id || r.SourceId == local.Feature.Id);
        Assert.Equal(feature.Id, Assert.Single(db.Records(), r => r.EntityType == ManagerSyncEntityType.Features && r.AcknowledgedRevision != null).SourceId);
    }

    [Fact]
    public async Task OptOutSendsNoDeletion()
    {
        using var db = new ManagerSyncDb();
        var tree = db.AddTree("Shop", "https://github.com/o/shop.git", 1);
        var engine = new ManagerSyncTestEngine(db);
        await engine.ScanAndPushAsync();
        var before = engine.Api.Batches.Count;

        // The operator clears the remote; the Project is now local-only and not opted in.
        SetRemote(db, tree.Project.Id, "");
        for (var cycle = 0; cycle < 3; cycle++)
        {
            await engine.ScanAndPushAsync();
        }

        Assert.Empty(Sent(engine, before));
        Assert.All(Ids(tree), id =>
        {
            var row = db.Record(TypeOf(tree, id), id);
            Assert.True(row.Excluded);
            Assert.False(row.Deleted);
            Assert.Null(row.HeldReason);
        });
        Assert.Empty(await engine.Outbox.PendingAsync());
        Assert.Empty(db.Held());
    }

    [Fact]
    public async Task LocalDeleteWhileExcludedIsHeldBackUntilOptIn()
    {
        using var db = new ManagerSyncDb();
        var tree = db.AddTree("Shop", "https://github.com/o/shop.git", 1);
        var engine = new ManagerSyncTestEngine(db);
        await engine.ScanAndPushAsync();
        SetRemote(db, tree.Project.Id, "");
        await engine.ScanAndPushAsync();
        var before = engine.Api.Batches.Count;

        db.Write(context => context.FeatureLogs.Remove(context.FeatureLogs.Single()));
        await engine.ScanAndPushAsync();
        await engine.ScanAndPushAsync();

        Assert.Empty(Sent(engine, before));
        var log = db.Record(ManagerSyncEntityType.FeatureLogs, tree.Log.Id);
        Assert.True(log.Deleted);
        Assert.True(log.Excluded);

        SetCapabilities(db, ManagerSyncCapabilities.LocalOnlyProjects);
        OptIn(db, tree.Project.Id);
        await engine.ScanAndPushAsync(capabilities: [ManagerSyncCapabilities.LocalOnlyProjects]);

        var sent = Sent(engine, before);
        Assert.Single(sent, r => r.Deleted);
        Assert.Equal(tree.Log.Id, sent.Single(r => r.Deleted).SourceId);
        // Only the Project changed (it now says local_only); the rest is not resent.
        Assert.Equal(new[] { tree.Project.Id, tree.Log.Id }.Order(), sent.Select(r => r.SourceId).Order());
        Assert.False(db.Record(ManagerSyncEntityType.FeatureLogs, tree.Log.Id).Excluded);
    }

    [Fact]
    public async Task AllExcludedWorkItemAlreadyOnManagerGetsNoTombstone()
    {
        using var db = new ManagerSyncDb();
        var remote = db.AddTree("Remote", "https://github.com/o/remote.git", 1);
        var local = db.AddProject("Local", "");
        db.Write(context =>
        {
            context.Features.Remove(context.Features.Single());
            context.WorkItemProjects.Add(new WorkItemProject { WorkItemId = remote.WorkItem.Id, ProjectId = local.Id });
        });
        var engine = new ManagerSyncTestEngine(db);
        await engine.ScanAndPushAsync();
        Assert.NotNull(db.Record(ManagerSyncEntityType.WorkItems, remote.WorkItem.Id).AcknowledgedRevision);
        var before = engine.Api.Batches.Count;

        db.Write(context => context.WorkItemProjects.Remove(context.WorkItemProjects.Single(l => l.Id == remote.Link.Id)));
        await engine.ScanAndPushAsync();

        var row = db.Record(ManagerSyncEntityType.WorkItems, remote.WorkItem.Id);
        Assert.True(row.Excluded);
        Assert.False(row.Deleted);
        Assert.DoesNotContain(Sent(engine, before), r => r.SourceId == remote.WorkItem.Id);
        // The removed eligible link itself is an ordinary deletion.
        Assert.Contains(Sent(engine, before), r => r.SourceId == remote.Link.Id && r.Deleted);
    }

    [Fact]
    public async Task OptInAgainSendsAsOrdinaryUpdates()
    {
        using var db = new ManagerSyncDb();
        var tree = db.AddTree("Shop", "https://github.com/o/shop.git", 1);
        var engine = new ManagerSyncTestEngine(db);
        await engine.ScanAndPushAsync();
        SetRemote(db, tree.Project.Id, "");
        await engine.ScanAndPushAsync();
        db.Write(context => context.FeatureDocs.Single().Contents = "changed while excluded");
        await engine.ScanAndPushAsync();
        var revisions = db.Records().ToDictionary(r => r.SourceId, r => r.Revision);
        var before = engine.Api.Batches.Count;

        SetRemote(db, tree.Project.Id, "https://github.com/o/shop.git");
        await engine.ScanAndPushAsync();

        var sent = Sent(engine, before);
        Assert.Equal([tree.Doc.Id], sent.Select(r => r.SourceId));
        Assert.False(sent.Single().Deleted);
        Assert.True(db.Record(ManagerSyncEntityType.FeatureDocs, tree.Doc.Id).Revision > revisions[tree.Doc.Id]);
        Assert.All(db.Records(), r => Assert.False(r.Excluded));
        Assert.All(engine.Api.SessionRequests, r => Assert.Equal(ManagerSyncTestEngine.Epoch, r.SourceEpoch));
    }

    [Fact]
    public async Task OptedInLocalOnlySendsLocalOnlyFlag()
    {
        using var db = new ManagerSyncDb();
        var tree = db.AddTree("Local", "", 1);
        OptIn(db, tree.Project.Id);
        SetCapabilities(db, ManagerSyncCapabilities.LocalOnlyProjects);
        var engine = new ManagerSyncTestEngine(db);

        await engine.ScanAndPushAsync(capabilities: [ManagerSyncCapabilities.LocalOnlyProjects]);

        var project = Sent(engine).Single(r => r.SourceId == tree.Project.Id).Data!;
        Assert.True(project["local_only"]!.GetValue<bool>());
        Assert.False(project.ContainsKey("remote_repo_url"));
        Assert.All(Ids(tree), id => Assert.Contains(Sent(engine), r => r.SourceId == id));
        Assert.Empty(db.Held());
    }

    [Fact]
    public async Task OptedInLocalOnlyHeldOnOlderManager()
    {
        using var db = new ManagerSyncDb();
        var tree = db.AddTree("Local", "", 1);
        OptIn(db, tree.Project.Id);
        var engine = new ManagerSyncTestEngine(db);

        await engine.ScanAndPushAsync();

        var project = db.Record(ManagerSyncEntityType.Projects, tree.Project.Id);
        Assert.Equal(ManagerHoldKind.NeedsManagerUpgrade, project.HoldKind);
        Assert.Equal(ManagerSyncValidator.LocalOnlyNeedsUpgrade, project.HeldReason);
        Assert.All(tree.Dependents, d => Assert.NotNull(db.Record(d.Type, d.Id).HeldReason));
        Assert.DoesNotContain(Sent(engine), r => r.SourceId == tree.Project.Id || tree.Dependents.Any(d => d.Id == r.SourceId));

        SetCapabilities(db, ManagerSyncCapabilities.LocalOnlyProjects);
        await engine.ScanAndPushAsync(capabilities: [ManagerSyncCapabilities.LocalOnlyProjects]);

        Assert.Empty(db.Held());
        Assert.All(Ids(tree), id => Assert.Contains(Sent(engine), r => r.SourceId == id));
    }

    [Fact]
    public void OtherProjectPayloadsAndHashesUnchanged()
    {
        var mapper = ManagerSyncGraph.Mapper();
        var project = new Project
        {
            Name = "Shop",
            Description = "d",
            RemoteRepoUrl = "https://github.com/o/shop.git",
            Architecture = "a",
            SyncWithoutRemote = true,
        };

        var json = ManagerSyncCanonicalJson.Serialize(mapper.Map(project));

        const string before =
            """{"name":"Shop","description":"d","remote_repo_url":"https://github.com/o/shop.git","architecture":"a","discovery":null,"theme":null,"design":null,"standards":null,"model":null,"governance":null}""";
        Assert.Equal(before, json);
        Assert.DoesNotContain("local_only", json);
        Assert.Equal(ManagerSyncCanonicalJson.ContentHash(before), ManagerSyncCanonicalJson.Hash(mapper.Map(project)));
    }

    [Theory]
    [InlineData("", false)]
    [InlineData("   ", false)]
    [InlineData("", true)]
    public void NoPlaceholderUrlEverSent(string remote, bool optedIn)
    {
        var dto = ManagerSyncGraph.Mapper().Map(new Project { Name = "Local", RemoteRepoUrl = remote, SyncWithoutRemote = optedIn });
        var json = JsonNode.Parse(ManagerSyncCanonicalJson.Serialize(dto))!.AsObject();

        if (json.TryGetPropertyValue("remote_repo_url", out var value))
        {
            Assert.Null(value);
        }

        Assert.Equal(optedIn ? true : null, dto.LocalOnly);
    }

    [Fact]
    public async Task ExcludedRecordsSkippedByRetryAndResend()
    {
        using var db = new ManagerSyncDb();
        var tree = db.AddTree("Shop", "https://github.com/o/shop.git", 1);
        var engine = new ManagerSyncTestEngine(db);
        await engine.ScanAndPushAsync();
        SetRemote(db, tree.Project.Id, "");
        await engine.ScanAndPushAsync();
        var revisions = db.Records().ToDictionary(r => r.SourceId, r => r.Revision);
        var before = engine.Api.Batches.Count;

        Assert.Equal(0, await new ManagerHoldRetry(db, engine.Scanner).RetryAsync(ManagerHoldRetryRequest.All()));
        Assert.Equal(0, await new ManagerResend(db, engine.Scanner).ResendAsync(new ManagerResendRequest(ProjectId: tree.Project.Id)));
        await engine.ScanAndPushAsync();

        Assert.Empty(Sent(engine, before));
        Assert.All(db.Records().Where(r => r.Excluded), r => Assert.Equal(revisions[r.SourceId], r.Revision));
    }

    private static ManagerSyncEntityType TypeOf(ProjectTree tree, Guid id) =>
        id == tree.Project.Id ? ManagerSyncEntityType.Projects
        : id == tree.WorkItem.Id ? ManagerSyncEntityType.WorkItems
        : tree.Dependents.Single(d => d.Id == id).Type;
}
