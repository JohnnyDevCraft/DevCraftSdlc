using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;

namespace DevCraft.Service.Tests;

[Collection("Service")]
public class RepoGroupApiTests : IClassFixture<ServiceFactory>
{
    private readonly ServiceFactory _factory;

    public RepoGroupApiTests(ServiceFactory factory)
    {
        _factory = factory;
        _factory.CreateClient().Dispose();
    }

    private string GroupFolder(params (string Folder, string? Origin)[] repos)
    {
        var root = Path.Combine(_factory.Root, "group-" + Guid.NewGuid().ToString("N")[..6]);
        foreach (var (folder, origin) in repos)
        {
            var git = Path.Combine(root, folder, ".git");
            Directory.CreateDirectory(git);
            File.WriteAllText(Path.Combine(git, "config"), origin is null ? "[core]\n" : $"[remote \"origin\"]\n\turl = {origin}\n");
        }

        Directory.CreateDirectory(root);
        return root;
    }

    [Fact]
    public async Task Create_RunsScanAndReturnsReport()
    {
        var id = Guid.NewGuid().ToString("N")[..6];
        var path = GroupFolder(($"svc-{id}", $"https://github.com/acme/svc-{id}.git"), ("notes-" + id, null));

        var response = await _factory.Authorized().PostAsJsonAsync("/api/repo-groups", new { name = "G" + id, path, forPrs = false, sortOrder = 9 });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonObject>();
        Assert.Equal("G" + id, body!["group"]!["name"]!.GetValue<string>());
        Assert.Equal(2, body["scan"]!["added"]!.GetValue<int>());
        Assert.Equal(1, body["scan"]!["localOnly"]!.GetValue<int>());
    }

    [Fact]
    public async Task Rescan_ReturnsReport_AndMarksMissing()
    {
        var id = Guid.NewGuid().ToString("N")[..6];
        var path = GroupFolder(($"app-{id}", $"https://github.com/acme/app-{id}.git"));
        var client = _factory.Authorized();
        var created = await (await client.PostAsJsonAsync("/api/repo-groups", new { name = "R" + id, path, forPrs = false, sortOrder = 9 }))
            .Content.ReadFromJsonAsync<JsonObject>();
        var groupId = created!["group"]!["id"]!.GetValue<string>();
        Directory.Delete(Path.Combine(path, $"app-{id}"), recursive: true);

        var response = await client.PostAsync($"/api/repo-groups/{groupId}/rescan", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var scan = await response.Content.ReadFromJsonAsync<JsonObject>();
        Assert.Equal($"app-{id}", scan!["missing"]!.AsArray().Single()!.GetValue<string>());
        var repos = await client.GetFromJsonAsync<JsonArray>("/api/repos");
        Assert.True(repos!.Single(r => r!["folderName"]!.GetValue<string>() == $"app-{id}")!["missing"]!.GetValue<bool>());
    }

    [Fact]
    public async Task Rescan_UnknownGroup_Returns404()
    {
        var response = await _factory.Authorized().PostAsync($"/api/repo-groups/{Guid.NewGuid()}/rescan", null);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
