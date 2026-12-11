using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using DevCraft.Core.Launching;
using Microsoft.Extensions.DependencyInjection;

namespace DevCraft.Service.Tests;

/// <summary>GET /api/editors and the VS Code choice in PUT /api/settings (WI-143 R1.4-R1.7).</summary>
[Collection("Service")]
public class EditorsApiTests : IClassFixture<ServiceFactory>, IDisposable
{
    private static readonly EditorInstall Second =
        new("vscode:/Users/me/Applications/Visual Studio Code.app", "Visual Studio Code (~/Applications)", "/Users/me/Applications/Visual Studio Code.app", "Visual Studio Code");

    private readonly ServiceFactory _factory;

    public EditorsApiTests(ServiceFactory factory)
    {
        _factory = factory;
        _factory.CreateClient().Dispose();
        _factory.Editors.Reset();
    }

    public void Dispose() => _factory.Editors.Reset();

    private ServiceEnvironment Environment => _factory.Services.GetRequiredService<ServiceEnvironment>();

    private async Task<HttpResponseMessage> SaveEditor(string id)
    {
        var settings = await _factory.Authorized().GetFromJsonAsync<JsonObject>("/api/settings");
        settings!["editor"]!["vsCode"]!["id"] = id;
        return await _factory.Authorized().PutAsJsonAsync("/api/settings", settings);
    }

    [Fact]
    public async Task RescanReturnsItemsWithMessages()
    {
        var client = _factory.Authorized();

        var first = await client.GetFromJsonAsync<JsonObject>("/api/editors");
        _factory.Editors.Installs = [];
        var second = await client.GetFromJsonAsync<JsonObject>("/api/editors");

        var item = first!["items"]!.AsArray().Single()!;
        Assert.Equal(ScriptedEditorDiscoverer.Stable.Id, item["id"]!.GetValue<string>());
        Assert.Equal("Visual Studio Code", item["name"]!.GetValue<string>());
        Assert.Equal(ScriptedEditorDiscoverer.Stable.Path, item["path"]!.GetValue<string>());
        Assert.True(item["available"]!.GetValue<bool>());
        Assert.True(item["supported"]!.GetValue<bool>());
        Assert.Empty(second!["items"]!.AsArray());
        Assert.Equal(EditorChoice.NoneFound, second["message"]!.GetValue<string>());
    }

    [Fact]
    public async Task SavingUndetectedEditorIsRejected()
    {
        var rejected = await SaveEditor("vscode:/nowhere");
        Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
        Assert.Contains("Visual Studio Code [vscode:/Applications/Visual Studio Code.app]", await rejected.Content.ReadAsStringAsync());

        var saved = await SaveEditor(ScriptedEditorDiscoverer.Stable.Id);
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        Assert.False((await saved.Content.ReadFromJsonAsync<JsonObject>())!["restartRequired"]!.GetValue<bool>());
        var file = await File.ReadAllTextAsync(Environment.AppConfigPath);
        Assert.Contains(ScriptedEditorDiscoverer.Stable.Id, file, StringComparison.Ordinal);
        Assert.Contains(ScriptedEditorDiscoverer.Stable.Path, file, StringComparison.Ordinal);
        await SaveEditor("");
    }

    [Fact]
    public async Task SavedValidSelectionNotReplacedByRescan()
    {
        await SaveEditor(ScriptedEditorDiscoverer.Stable.Id);
        _factory.Editors.Installs = [Second, ScriptedEditorDiscoverer.Stable];

        var listing = await _factory.Authorized().GetFromJsonAsync<JsonObject>("/api/editors");

        Assert.Equal(ScriptedEditorDiscoverer.Stable.Id, listing!["selected"]!.GetValue<string>());
        Assert.Equal(2, listing["items"]!.AsArray().Count);
        await SaveEditor("");
    }

    [Fact]
    public async Task TerminalsListFolderSupportAndMessage()
    {
        var body = await _factory.Authorized().GetFromJsonAsync<JsonObject>("/api/terminals");

        Assert.All(body!["terminals"]!.AsArray(), t => _ = t!["folderSupported"]!.GetValue<bool>());
        Assert.Contains(body["terminals"]!.AsArray(), t => t!["folderSupported"]!.GetValue<bool>() && t["message"] is null);
    }
}
