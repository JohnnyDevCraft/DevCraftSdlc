using System.Net.Http.Json;
using System.Text.Json.Nodes;
using DevCraft.Core.Domain;

namespace DevCraft.Service.Tests;

/// <summary>The Work Item list's project ids, the <c>?projectId=</c> filter and real counts after a save (Beta 12 TEST-023, R3.3).</summary>
[Collection("Service")]
public sealed class WorkItemListApiTests : IClassFixture<ServiceFactory>
{
    private readonly ServiceFactory _factory;

    public WorkItemListApiTests(ServiceFactory factory)
    {
        _factory = factory;
        _factory.CreateClient().Dispose();
    }

    private (Guid Api, Guid Web) SeedProjects() => _factory.WithDb(db =>
    {
        var api = new Project { Name = "List Api " + Guid.NewGuid().ToString("N")[..6], RemoteRepoUrl = "https://example.test/api" };
        var web = new Project { Name = "List Web " + Guid.NewGuid().ToString("N")[..6], RemoteRepoUrl = "https://example.test/web" };
        db.Projects.AddRange(api, web);
        db.SaveChanges();
        return (api.Id, web.Id);
    });

    private Guid SeedItem(string name, params (Guid ProjectId, bool Writes)[] links) => _factory.WithDb(db =>
    {
        var item = new WorkItem { Name = name, Number = Random.Shared.Next(100_000, 900_000) };
        foreach (var (projectId, writes) in links)
        {
            item.Projects.Add(new WorkItemProject { ProjectId = projectId, Writes = writes });
        }

        db.WorkItems.Add(item);
        db.SaveChanges();
        return item.Id;
    });

    [Fact]
    public async Task ListIncludesProjectIds()
    {
        var (api, web) = SeedProjects();
        var id = SeedItem("Two projects", (api, true), (web, false));

        var list = (await _factory.Authorized().GetFromJsonAsync<JsonArray>("/api/workitems"))!;

        var row = list.Single(w => w!["id"]!.GetValue<Guid>() == id)!;
        var projects = row["projects"]!.AsArray();
        Assert.Equal(2, projects.Count);
        var apiLink = projects.Single(p => p!["projectId"]!.GetValue<Guid>() == api)!;
        Assert.True(apiLink["writes"]!.GetValue<bool>());
        Assert.StartsWith("List Api", apiLink["name"]!.GetValue<string>());
        Assert.False(projects.Single(p => p!["projectId"]!.GetValue<Guid>() == web)!["writes"]!.GetValue<bool>());
    }

    [Fact]
    public async Task FilterByProjectIncludesMultiProjectItems()
    {
        var (api, web) = SeedProjects();
        var both = SeedItem("Both", (api, true), (web, true));
        var webOnly = SeedItem("Web only", (web, true));
        var none = SeedItem("Unlinked");

        var list = (await _factory.Authorized().GetFromJsonAsync<JsonArray>($"/api/workitems?projectId={api}"))!;

        var ids = list.Select(w => w!["id"]!.GetValue<Guid>()).ToList();
        Assert.Contains(both, ids);
        Assert.DoesNotContain(webOnly, ids);
        Assert.DoesNotContain(none, ids);
        Assert.All(list, w => Assert.Contains(w!["projects"]!.AsArray(), p => p!["projectId"]!.GetValue<Guid>() == api));
    }

    [Fact]
    public async Task PostAndPutReturnRealFeatureCount()
    {
        var (api, _) = SeedProjects();
        var client = _factory.Authorized();
        var created = (await (await client.PostAsJsonAsync("/api/workitems", new { name = "Counted", projects = new[] { new { projectId = api, writes = true } } }))
            .Content.ReadFromJsonAsync<JsonObject>())!;
        var id = created["id"]!.GetValue<Guid>();
        Assert.Equal(0, created["featureCount"]!.GetValue<int>());
        Assert.Single(created["projects"]!.AsArray());

        _factory.WithDb(db =>
        {
            db.Features.Add(new Feature { Name = "One", ProjectId = api, WorkItemId = id });
            db.Features.Add(new Feature { Name = "Two", ProjectId = api, WorkItemId = id });
            return db.SaveChanges();
        });

        var updated = (await (await client.PutAsJsonAsync($"/api/workitems/{id}", new { name = "Counted again" })).Content.ReadFromJsonAsync<JsonObject>())!;

        Assert.Equal(2, updated["featureCount"]!.GetValue<int>());
        Assert.Equal("Counted again", updated["name"]!.GetValue<string>());
        Assert.Single(updated["projects"]!.AsArray());
    }
}
