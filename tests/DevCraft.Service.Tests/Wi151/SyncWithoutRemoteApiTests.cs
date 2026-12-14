using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using DevCraft.Core.Automation;
using DevCraft.Core.Domain;

namespace DevCraft.Service.Tests.Wi151;

/// <summary>
/// TEST-075 (WI-151 TASK-075, D3, R15): "Sync without a remote" is off by default, only its own endpoint changes it, the
/// Project read shows it, and the API reference says to ask first.
/// </summary>
[Collection("Service")]
public sealed class SyncWithoutRemoteApiTests : IDisposable
{
    private readonly ServiceFactory _factory = new();
    private readonly HttpClient _client;

    public SyncWithoutRemoteApiTests() => _client = _factory.Authorized();

    public void Dispose()
    {
        _client.Dispose();
        _factory.Dispose();
    }

    [Fact]
    public async Task SwitchDefaultsOffAndOnlyDedicatedEndpointChangesIt()
    {
        var created = await (await _client.PostAsJsonAsync("/api/projects", new { name = "Local", syncWithoutRemote = true })).Content.ReadFromJsonAsync<JsonObject>();
        Assert.False(created!["syncWithoutRemote"]!.GetValue<bool>());
        var id = created["id"]!.GetValue<Guid>();

        var put = await _client.PutAsJsonAsync($"/api/projects/{id}", new { name = "Local", syncWithoutRemote = true });
        Assert.Equal(HttpStatusCode.OK, put.StatusCode);
        Assert.False(Stored(id));

        var response = await _client.PutAsJsonAsync($"/api/projects/{id}/sync-without-remote", new { enabled = true });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True((await response.Content.ReadFromJsonAsync<JsonObject>())!["enabled"]!.GetValue<bool>());
        Assert.True(Stored(id));
        var read = await _client.GetFromJsonAsync<JsonObject>($"/api/projects/{id}");
        Assert.True(read!["syncWithoutRemote"]!.GetValue<bool>());
        var log = await _client.GetFromJsonAsync<JsonObject>("/api/service-log?contains=" + Uri.EscapeDataString("Sync without a remote"));
        Assert.Equal(1, log!["total"]!.GetValue<int>());

        Assert.True((await _client.PutAsJsonAsync($"/api/projects/{id}/sync-without-remote", new { enabled = false })).IsSuccessStatusCode);
        Assert.False(Stored(id));
    }

    [Fact]
    public async Task MissingValueOrProjectIsRefused()
    {
        var id = _factory.WithDb(db =>
        {
            var project = new Project { Name = "Local" };
            db.Projects.Add(project);
            db.SaveChanges();
            return project.Id;
        });

        Assert.Equal(HttpStatusCode.BadRequest, (await _client.PutAsJsonAsync($"/api/projects/{id}/sync-without-remote", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.PutAsJsonAsync($"/api/projects/{Guid.NewGuid()}/sync-without-remote", new { enabled = true })).StatusCode);
        Assert.False(Stored(id));
    }

    [Fact]
    public void ApiReferenceSaysAskFirst()
    {
        var text = ApiReferenceWriter.Render("http://127.0.0.1:5517", "/data/api-token", [new ApiEndpointInfo("PUT", "/api/projects/{id:guid}/sync-without-remote")]);

        Assert.Contains("| `PUT /api/projects/{id:guid}/sync-without-remote` |  | ask first |", text, StringComparison.Ordinal);
        Assert.Contains("sync-without-remote", text[..text.IndexOf("## Main resources", StringComparison.Ordinal)], StringComparison.Ordinal);
    }

    private bool Stored(Guid id) => _factory.WithDb(db => db.Projects.Single(p => p.Id == id).SyncWithoutRemote);
}
