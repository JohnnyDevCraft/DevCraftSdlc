using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using DevCraft.Core.Domain;
using DevCraft.Core.Tests;

namespace DevCraft.Service.Tests;

/// <summary>Lock / Unlock Repo Group (WI-143 R4.2, R4.3, R4.9, R12.3): a persisted manual hold, independent of leases.</summary>
[Collection("Service")]
public class RepoGroupLockApiTests : IClassFixture<ServiceFactory>, IDisposable
{
    private readonly ServiceFactory _factory;
    private readonly GitSandbox _sandbox = new();

    public RepoGroupLockApiTests(ServiceFactory factory)
    {
        _factory = factory;
        _factory.CreateClient().Dispose();
    }

    public void Dispose() => _sandbox.Dispose();

    private static Guid SeedGroup(ServiceFactory factory, string path, string? folder = null) => factory.WithDb(db =>
    {
        var group = new RepoGroup { Name = "L" + Guid.NewGuid().ToString("N")[..6], Path = path, SortOrder = 7 };
        db.RepoGroups.Add(group);
        if (folder is not null)
        {
            var project = new Project { Name = "Lock" + Guid.NewGuid().ToString("N")[..6], RemoteRepoUrl = "https://example.test/lock" };
            db.Repos.Add(new Repo { Project = project, RepoGroup = group, FolderName = folder });
        }

        db.SaveChanges();
        return group.Id;
    });

    private RepoGroup Stored(Guid id) => _factory.WithDb(db => db.RepoGroups.Single(g => g.Id == id));

    [Fact]
    public async Task LockAndUnlockAreIdempotentAndLogged()
    {
        var id = SeedGroup(_factory, _sandbox.Root);
        var client = _factory.Authorized();

        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync($"/api/repo-groups/{id}/lock", new { note = "release freeze" })).StatusCode);
        var first = Stored(id).LockedAt;
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync($"/api/repo-groups/{id}/lock", new { note = "release freeze" })).StatusCode);
        Assert.Equal(first, Stored(id).LockedAt);
        Assert.True(Stored(id).IsLocked);

        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync($"/api/repo-groups/{id}/unlock", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync($"/api/repo-groups/{id}/unlock", null)).StatusCode);
        var unlocked = Stored(id);
        Assert.False(unlocked.IsLocked);
        Assert.Null(unlocked.LockedAt);
        Assert.Null(unlocked.LockNote);

        var name = unlocked.Name;
        var locked = await client.GetFromJsonAsync<JsonObject>("/api/service-log?contains=" + Uri.EscapeDataString($"Repo Group {name} locked by the operator"));
        var released = await client.GetFromJsonAsync<JsonObject>("/api/service-log?contains=" + Uri.EscapeDataString($"Repo Group {name} unlocked by the operator"));
        Assert.True(locked!["total"]!.GetValue<int>() >= 1);
        Assert.True(released!["total"]!.GetValue<int>() >= 1);
    }

    /// <summary>PR #16 review nit: a lock or unlock that changes nothing is not logged again.</summary>
    [Fact]
    public async Task RepeatedLockAndUnlockAreLoggedOnce()
    {
        var id = SeedGroup(_factory, _sandbox.Root);
        var client = _factory.Authorized();
        await client.PostAsJsonAsync($"/api/repo-groups/{id}/lock", new { note = "freeze" });
        await client.PostAsJsonAsync($"/api/repo-groups/{id}/lock", new { note = "freeze" });
        await client.PostAsync($"/api/repo-groups/{id}/unlock", null);
        await client.PostAsync($"/api/repo-groups/{id}/unlock", null);

        var name = Stored(id).Name;
        var locked = await client.GetFromJsonAsync<JsonObject>("/api/service-log?contains=" + Uri.EscapeDataString($"Repo Group {name} locked by the operator"));
        var released = await client.GetFromJsonAsync<JsonObject>("/api/service-log?contains=" + Uri.EscapeDataString($"Repo Group {name} unlocked by the operator"));
        Assert.Equal(1, locked!["total"]!.GetValue<int>());
        Assert.Equal(1, released!["total"]!.GetValue<int>());
    }

    /// <summary>PR #16 review (R12.3): locking a group with an open run leaves the run open and stops nothing.</summary>
    [Fact]
    public async Task LockLeavesOpenRunsAlone()
    {
        var id = SeedGroup(_factory, _sandbox.Root, "busy");
        var runId = _factory.WithDb(db =>
        {
            var repo = db.Repos.Single(r => r.RepoGroupId == id);
            var item = new WorkItem { Name = "Busy", Number = 7301, Status = WorkItemStatus.InProgress, AutomationLevel = AutomationLevel.None };
            var feature = new Feature { Name = "Busy", Status = FeatureStatus.Implementation, ProjectId = repo.ProjectId, WorkItem = item, RepoId = repo.Id, IsActive = true };
            var run = new AgentRun { Kind = AgentRunKind.StepAgent, Feature = feature, Status = FeatureStatus.Implementation, StartedAt = DateTime.UtcNow };
            db.AgentRuns.Add(run);
            db.SaveChanges();
            return run.Id;
        });
        var callsBefore = _factory.Launcher.Calls.Count(c => c.RunId == runId);

        var response = await _factory.Authorized().PostAsJsonAsync($"/api/repo-groups/{id}/lock", new { note = "hold" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Null(_factory.WithDb(db => db.AgentRuns.Single(r => r.Id == runId).EndedAt));
        Assert.Equal(callsBefore, _factory.Launcher.Calls.Count(c => c.RunId == runId && c.Call is "RequestStop" or "ForceStop"));
        Assert.Equal(id, _factory.WithDb(db => db.Repos.Single(r => r.Id == db.Features.Single(f => f.Name == "Busy" && f.WorkItem.Number == 7301).RepoId).RepoGroupId));
    }

    [Fact]
    public async Task LockOfUnknownGroupIsNotFound()
    {
        var response = await _factory.Authorized().PostAsJsonAsync($"/api/repo-groups/{Guid.NewGuid()}/lock", new { });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task LockSurvivesServiceRestart()
    {
        var root = Path.Combine(Path.GetTempPath(), "devcraft-restart-" + Guid.NewGuid().ToString("N"));
        try
        {
            Guid id;
            using (var first = new SharedRootServiceFactory(root))
            {
                id = SeedGroup(first, _sandbox.Root);
                var response = await first.Authorized().PostAsJsonAsync($"/api/repo-groups/{id}/lock", new { note = "hold for demo" });
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            }

            using var second = new SharedRootServiceFactory(root);
            var group = await second.Authorized().GetFromJsonAsync<JsonObject>($"/api/repo-groups/{id}");
            Assert.True(group!["isLocked"]!.GetValue<bool>());
            Assert.Equal("hold for demo", group["lockNote"]!.GetValue<string>());
        }
        finally
        {
            try
            {
                Directory.Delete(root, recursive: true);
            }
            catch (IOException)
            {
            }
        }
    }

    [Fact]
    public async Task RescanKeepsLock()
    {
        var remote = _sandbox.CreateRemote();
        _sandbox.Clone(remote, "scanned");
        var id = SeedGroup(_factory, _sandbox.Root);
        var client = _factory.Authorized();
        await client.PostAsJsonAsync($"/api/repo-groups/{id}/lock", new { note = "keep" });

        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync($"/api/repo-groups/{id}/rescan", null)).StatusCode);

        var group = Stored(id);
        Assert.True(group.IsLocked);
        Assert.Equal("keep", group.LockNote);
        Assert.True(_factory.WithDb(db => db.Repos.Any(r => r.RepoGroupId == id && r.FolderName == "scanned")));
    }

    [Fact]
    public async Task EditDoesNotClearLock()
    {
        var id = SeedGroup(_factory, _sandbox.Root);
        var client = _factory.Authorized();
        await client.PostAsJsonAsync($"/api/repo-groups/{id}/lock", new { note = "keep" });
        var group = Stored(id);

        var response = await client.PutAsJsonAsync($"/api/repo-groups/{id}", new { name = group.Name + "x", path = group.Path, forPrs = false, sortOrder = 9 });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(Stored(id).IsLocked);
        Assert.Equal("keep", Stored(id).LockNote);
    }

    [Fact]
    public async Task CreateIgnoresLockFields()
    {
        var response = await _factory.Authorized().PostAsJsonAsync("/api/repo-groups",
            new { name = "Created" + Guid.NewGuid().ToString("N")[..6], path = _sandbox.Root, isLocked = true, lockNote = "no" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonObject>();
        var id = body!["group"]!["id"]!.GetValue<Guid>();
        Assert.False(Stored(id).IsLocked);
        Assert.Null(Stored(id).LockNote);
    }

    [Fact]
    public async Task LockVisibleInListAndDetailsEndpoints()
    {
        var id = SeedGroup(_factory, _sandbox.Root);
        var client = _factory.Authorized();

        await client.PostAsJsonAsync($"/api/repo-groups/{id}/lock", new { note = "visible" });
        var listed = (await client.GetFromJsonAsync<JsonArray>("/api/repo-groups"))!.Single(g => g!["id"]!.GetValue<Guid>() == id)!;
        var details = await client.GetFromJsonAsync<JsonObject>($"/api/repo-groups/{id}/details");
        Assert.True(listed["isLocked"]!.GetValue<bool>());
        Assert.True(details!["locked"]!.GetValue<bool>());
        Assert.Equal("visible", details["lockNote"]!.GetValue<string>());

        await client.PostAsync($"/api/repo-groups/{id}/unlock", null);
        listed = (await client.GetFromJsonAsync<JsonArray>("/api/repo-groups"))!.Single(g => g!["id"]!.GetValue<Guid>() == id)!;
        details = await client.GetFromJsonAsync<JsonObject>($"/api/repo-groups/{id}/details");
        Assert.False(listed["isLocked"]!.GetValue<bool>());
        Assert.False(details!["locked"]!.GetValue<bool>());
        Assert.Null(details["lockLabel"]);
    }
}
