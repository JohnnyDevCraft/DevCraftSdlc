using System.Text.Json.Nodes;
using DevCraft.Cli.Projects;
using DevCraft.Cli.Tests.Beta12;

namespace DevCraft.Cli.Tests.Wi151;

/// <summary>
/// TEST-076 (WI-151 TASK-076, R15): Projects > Edit shows "Sync without a remote" pre-filled in the Terminal.Gui form and
/// saves a change through its own endpoint; the detail view shows it.
/// </summary>
public sealed class SyncWithoutRemoteCliTests
{
    private static readonly Guid ProjectId = Guid.NewGuid();

    private static FakeApi Api(bool on) => new FakeApi()
        .On("GET", $"/api/projects/{ProjectId}", new JsonObject
        {
            ["id"] = ProjectId, ["name"] = "Local", ["remoteRepoUrl"] = "", ["description"] = "", ["architecture"] = "", ["syncWithoutRemote"] = on,
        })
        .On("PUT", $"/api/projects/{ProjectId}/sync-without-remote", new { ok = true, enabled = !on })
        .On("PUT", $"/api/projects/{ProjectId}", new JsonObject { ["id"] = ProjectId });

    [Fact]
    public void CliEditFormPrefillsAndSavesSwitch()
    {
        var api = Api(on: false);
        var console = new FakeConsoleInteraction([], [ProjectsMenu.Edit, ProjectsMenu.Back]);
        console.EnqueueFieldEdit(new Dictionary<string, string> { ["name"] = "Local", ["remoteRepoUrl"] = "", ["description"] = "", ["syncWithoutRemote"] = "yes" });

        new ProjectsMenu(CliSessions.Create(api, console), ProjectFlowsFactory.None).Open(ProjectId);

        var field = Assert.Single(console.FieldEditFields.Single(), f => f.Key == "syncWithoutRemote");
        Assert.Equal("no", field.InitialValue);
        Assert.Empty(console.AskPrompts);
        var sent = Assert.Single(api.Sent("PUT", $"/api/projects/{ProjectId}/sync-without-remote"));
        Assert.True(JsonNode.Parse(sent.Body!)!["enabled"]!.GetValue<bool>());
        // Nothing else changed, so the generic save is not called, and it would never carry the switch anyway.
        Assert.DoesNotContain(api.Sent("PUT", "/api/projects/"), s => s.Path == $"/api/projects/{ProjectId}");
        Assert.Contains(console.StatusMessages, m => m == "Sync without a remote: off");
    }

    [Fact]
    public void UnchangedSwitchSendsNoSwitchCall()
    {
        var api = Api(on: true);
        var console = new FakeConsoleInteraction([], [ProjectsMenu.Edit, ProjectsMenu.Back]);
        console.EnqueueFieldEdit(new Dictionary<string, string> { ["name"] = "Renamed", ["remoteRepoUrl"] = "", ["description"] = "", ["syncWithoutRemote"] = "yes" });

        new ProjectsMenu(CliSessions.Create(api, console), ProjectFlowsFactory.None).Open(ProjectId);

        Assert.Equal("yes", console.FieldEditFields.Single().Single(f => f.Key == "syncWithoutRemote").InitialValue);
        Assert.Empty(api.Sent("PUT", $"/api/projects/{ProjectId}/sync-without-remote"));
        var saved = Assert.Single(api.Sent("PUT", "/api/projects/"), s => s.Path == $"/api/projects/{ProjectId}");
        Assert.Equal("Renamed", JsonNode.Parse(saved.Body!)!["name"]!.GetValue<string>());
    }
}
