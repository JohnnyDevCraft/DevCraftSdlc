using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using DevCraft.Core.Domain;
using DevCraft.Core.Tests;

namespace DevCraft.Service.Tests;

/// <summary>GET /api/repo-groups/{id}/details: a group's copies with live Git state and holders (Spec E, Req 21-22).</summary>
[Collection("Service")]
public class RepoGroupDetailsApiTests : IClassFixture<ServiceFactory>, IDisposable
{
    private readonly ServiceFactory _factory;
    private readonly GitSandbox _sandbox = new();

    public RepoGroupDetailsApiTests(ServiceFactory factory)
    {
        _factory = factory;
        _factory.CreateClient().Dispose();
    }

    public void Dispose() => _sandbox.Dispose();

    private string Folder() => "c-" + Guid.NewGuid().ToString("N")[..8];

    /// <summary>A group rooted in the sandbox; each entry is a folder (cloned unless missing) and an optional arrange step.</summary>
    private (Guid GroupId, Dictionary<string, Guid> Repos, Project Project) SeedGroup(bool forPrs, params (string Folder, bool Clone, Action<string>? Arrange)[] copies)
    {
        var remote = _sandbox.CreateRemote("r" + Guid.NewGuid().ToString("N")[..6]);
        foreach (var (folder, clone, arrange) in copies)
        {
            if (clone)
            {
                var path = _sandbox.Clone(remote, folder);
                arrange?.Invoke(path);
            }
            else
            {
                arrange?.Invoke(Path.Combine(_sandbox.Root, folder));
            }
        }

        return _factory.WithDb(db =>
        {
            var project = new Project { Name = "Details" + Guid.NewGuid().ToString("N")[..6], RemoteRepoUrl = remote };
            var group = new RepoGroup { Name = "D" + Guid.NewGuid().ToString("N")[..6], Path = _sandbox.Root, ForPrs = forPrs, SortOrder = 3 };
            db.RepoGroups.Add(group);
            var repos = new Dictionary<string, Guid>();
            foreach (var (folder, _, _) in copies)
            {
                var repo = new Repo { Project = project, RepoGroup = group, FolderName = folder };
                db.Repos.Add(repo);
                db.SaveChanges();
                repos[folder] = repo.Id;
            }

            db.SaveChanges();
            return (group.Id, repos, project);
        });
    }

    private async Task<JsonObject> Details(Guid groupId)
    {
        var response = await _factory.Authorized().GetAsync($"/api/repo-groups/{groupId}/details");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonObject>())!;
    }

    private static JsonNode Row(JsonObject details, string folder) =>
        details["repos"]!.AsArray().Single(r => r!["folderName"]!.GetValue<string>() == folder)!;

    private Guid AddFeature(Guid repoId, FeatureStatus status, string? branch, Action<WorkItem>? arrange = null) => _factory.WithDb(db =>
    {
        var repo = db.Repos.Single(r => r.Id == repoId);
        var item = new WorkItem { Name = "Holder item", Number = Random.Shared.Next(100_000, 900_000), Status = WorkItemStatus.InProgress };
        arrange?.Invoke(item);
        var feature = new Feature { Name = "Holder", Status = status, ProjectId = repo.ProjectId, WorkItem = item, RepoId = repoId, Branch = branch };
        db.Features.Add(feature);
        db.SaveChanges();
        return feature.Id;
    });

    [Fact]
    public async Task Details_TwoGroups_ReturnsOnlySelectedGroupsRepos()
    {
        var a = Folder();
        var b = Folder();
        var (groupA, _, _) = SeedGroup(false, (a, true, null));
        SeedGroup(false, (b, true, null));

        var details = await Details(groupA);

        Assert.Equal(a, details["repos"]!.AsArray().Single()!["folderName"]!.GetValue<string>());
        Assert.Equal(_sandbox.Root, details["path"]!.GetValue<string>());
    }

    [Fact]
    public async Task Details_ShowsLiveBranchNextToFeatureBranch()
    {
        var folder = Folder();
        var (groupId, repos, _) = SeedGroup(false, (folder, true, path => _sandbox.Must(path, "checkout", "-b", "operator/hotfix")));
        var featureId = AddFeature(repos[folder], FeatureStatus.Implementation, "john/feature/wi-9");

        var row = Row(await Details(groupId), folder);

        Assert.Equal("operator/hotfix", row["branch"]!.GetValue<string>());
        Assert.Equal("main", row["baseBranch"]!.GetValue<string>());
        var holder = row["holders"]!.AsArray().Single()!;
        Assert.Equal(featureId, holder["featureId"]!.GetValue<Guid>());
        Assert.Equal("john/feature/wi-9", holder["branch"]!.GetValue<string>());
    }

    [Fact]
    public async Task Details_Availability_IdleHeldReservedAndCleanupFailed()
    {
        var idle = Folder();
        var held = Folder();
        var reserved = Folder();
        var failed = Folder();
        var (groupId, repos, project) = SeedGroup(false, (idle, true, null), (held, true, null), (reserved, true, null), (failed, true, null));
        AddFeature(repos[held], FeatureStatus.Research, null);
        _factory.WithDb(db =>
        {
            // A second Project whose copy sits in the same group and is read (Reference Only) by another Work Item.
            var other = new Project { Name = "Reader" + Guid.NewGuid().ToString("N")[..6] };
            var readProject = new Project { Name = "ReadOnly" + Guid.NewGuid().ToString("N")[..6], RemoteRepoUrl = project.RemoteRepoUrl };
            var readCopy = db.Repos.Single(r => r.Id == repos[reserved]);
            readCopy.Project = readProject;
            var item = new WorkItem { Name = "Reads it", Number = Random.Shared.Next(100_000, 900_000), Status = WorkItemStatus.InProgress };
            item.Projects.Add(new WorkItemProject { Project = readProject, Writes = false });
            var otherCopy = new Repo { Project = other, RepoGroupId = readCopy.RepoGroupId, FolderName = "reader-own" };
            db.Features.Add(new Feature { Name = "Reader feature", Status = FeatureStatus.Research, Project = other, WorkItem = item, Repo = otherCopy });
            var failing = db.Repos.Single(r => r.Id == repos[failed]);
            failing.CleanupStatus = RepoCleanupStatus.Failed;
            failing.CleanupError = "main has commits that are not on its upstream";
            db.SaveChanges();
            return 0;
        });

        var details = await Details(groupId);

        Assert.Equal("Available", Row(details, idle)["availability"]!.GetValue<string>());
        var heldRow = Row(details, held);
        Assert.Equal("Held", heldRow["availability"]!.GetValue<string>());
        Assert.Equal("Writes", heldRow["holders"]!.AsArray().Single()!["kind"]!.GetValue<string>());
        var reservedRow = Row(details, reserved);
        Assert.Equal("Reserved", reservedRow["availability"]!.GetValue<string>());
        Assert.Equal("ReadOnly", reservedRow["holders"]!.AsArray().Single()!["kind"]!.GetValue<string>());
        var failedRow = Row(details, failed);
        Assert.Equal("Blocked", failedRow["availability"]!.GetValue<string>());
        Assert.Contains("not on its upstream", failedRow["blockedReason"]!.GetValue<string>());
        Assert.Equal("Failed", failedRow["cleanupStatus"]!.GetValue<string>());
        Assert.Contains("not on its upstream", failedRow["cleanupError"]!.GetValue<string>());
    }

    [Fact]
    public async Task Details_DirtyDetachedAndMissing_AreFlagged()
    {
        var dirty = Folder();
        var detached = Folder();
        var missing = Folder();
        var (groupId, _, _) = SeedGroup(false,
            (dirty, true, path => File.WriteAllText(Path.Combine(path, "new.txt"), "x")),
            (detached, true, path => _sandbox.Must(path, "checkout", "--detach")),
            (missing, false, null));

        var details = await Details(groupId);

        Assert.True(Row(details, dirty)["dirty"]!.GetValue<bool>());
        Assert.False(Row(details, dirty)["detached"]!.GetValue<bool>());
        Assert.True(Row(details, detached)["detached"]!.GetValue<bool>());
        Assert.Null(Row(details, detached)["branch"]);
        Assert.True(Row(details, missing)["missing"]!.GetValue<bool>());
        Assert.False(Row(details, missing)["dirty"]!.GetValue<bool>());
    }

    [Fact]
    public async Task Details_GitErrorOnOneRepo_ReportsRowErrorOnly()
    {
        var good = Folder();
        var broken = Folder();
        var (groupId, _, _) = SeedGroup(false, (good, true, null),
            (broken, false, path => Directory.CreateDirectory(Path.Combine(path, ".git"))));

        var details = await Details(groupId);

        Assert.False(string.IsNullOrWhiteSpace(Row(details, broken)["error"]?.GetValue<string>()));
        Assert.Null(Row(details, good)["error"]);
        Assert.Equal("main", Row(details, good)["branch"]!.GetValue<string>());
    }

    [Fact]
    public async Task Details_PrOnlyAndEmptyGroup_ReturnGroupWithNoHolders()
    {
        var folder = Folder();
        var (prGroup, _, _) = SeedGroup(true, (folder, true, null));
        var emptyGroup = _factory.WithDb(db =>
        {
            var group = new RepoGroup { Name = "Empty" + Guid.NewGuid().ToString("N")[..6], Path = "/tmp/empty" };
            db.RepoGroups.Add(group);
            db.SaveChanges();
            return group.Id;
        });

        var pr = await Details(prGroup);
        var empty = await Details(emptyGroup);

        Assert.True(pr["forPrs"]!.GetValue<bool>());
        Assert.Empty(Row(pr, folder)["holders"]!.AsArray());
        Assert.Empty(empty["repos"]!.AsArray());
    }

    [Fact]
    public async Task Details_UnknownGroup_Returns404()
    {
        var response = await _factory.Authorized().GetAsync($"/api/repo-groups/{Guid.NewGuid()}/details");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Details_PrGroup_ShowsReviewHolderAsReviewing()
    {
        var folder = Folder();
        var (groupId, repos, project) = SeedGroup(true, (folder, true, null));
        var featureId = _factory.WithDb(db =>
        {
            var item = new WorkItem { Name = "Reviewed", Number = Random.Shared.Next(100_000, 900_000), Status = WorkItemStatus.InProgress };
            var feature = new Feature { Name = "Under review", Status = FeatureStatus.Approval, ProjectId = project.Id, WorkItem = item };
            db.Features.Add(feature);
            db.AgentRuns.Add(new AgentRun { Kind = AgentRunKind.Review, Feature = feature, Status = FeatureStatus.Approval, WorkingDirectory = Path.Combine(_sandbox.Root, folder) });
            db.SaveChanges();
            return feature.Id;
        });

        var row = Row(await Details(groupId), folder);

        Assert.Equal("Reviewing", row["availability"]!.GetValue<string>());
        var holder = row["holders"]!.AsArray().Single()!;
        Assert.Equal("Review", holder["kind"]!.GetValue<string>());
        Assert.Equal(featureId, holder["featureId"]!.GetValue<Guid>());
    }

    [Fact]
    public async Task Details_MissingRepo_DoesNotClone()
    {
        var folder = Folder();
        var (groupId, _, _) = SeedGroup(false, (folder, false, null));

        var row = Row(await Details(groupId), folder);

        Assert.True(row["missing"]!.GetValue<bool>());
        Assert.False(Directory.Exists(Path.Combine(_sandbox.Root, folder)));
    }
    [Fact]
    public async Task DetailsShowLockSeparateFromAvailability()
    {
        var held = Folder();
        var idle = Folder();
        var (groupId, repos, _) = SeedGroup(false, (held, true, null), (idle, true, null));
        var featureId = AddFeature(repos[held], FeatureStatus.Implementation, "john/feature/locked");
        var number = _factory.WithDb(db => db.Features.Where(f => f.Id == featureId).Select(f => f.WorkItem.Number).Single());
        var client = _factory.Authorized();
        await client.PostAsJsonAsync($"/api/repo-groups/{groupId}/lock", new { note = "freeze" });

        var whileHeld = await Details(groupId);
        Assert.True(whileHeld["locked"]!.GetValue<bool>());
        Assert.Equal($"Locked (in use by WI-{number})", whileHeld["lockLabel"]!.GetValue<string>());
        Assert.Equal("Held", Row(whileHeld, held)["availability"]!.GetValue<string>());
        Assert.Equal("Available", Row(whileHeld, idle)["availability"]!.GetValue<string>());
        Assert.Equal(featureId, Row(whileHeld, held)["holders"]!.AsArray().Single()!["featureId"]!.GetValue<Guid>());

        _factory.WithDb(db =>
        {
            db.Features.Single(f => f.Id == featureId).Status = FeatureStatus.Canceled;
            return db.SaveChanges();
        });
        var released = await Details(groupId);
        Assert.Equal("Locked", released["lockLabel"]!.GetValue<string>());
    }
}
