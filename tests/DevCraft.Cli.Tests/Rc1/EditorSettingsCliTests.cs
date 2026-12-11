using System.Net;
using DevCraft.Cli.Settings;
using DevCraft.Cli.Tests.Beta12;

namespace DevCraft.Cli.Tests.Rc1;

/// <summary>
/// The CLI's VS Code choice and the single Rescan for terminals and VS Code installs (WI-143 R1.4-R1.7, TEST-044 to
/// TEST-046): same data and rules as the UI's Settings selectors.
/// </summary>
public sealed class EditorSettingsCliTests : IDisposable
{
    private const string StableId = "vscode:/Applications/Visual Studio Code.app";

    private readonly string _folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "devcraft-editor-cli-" + Guid.NewGuid().ToString("N"))).FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static object Editors(params object[] items) => new { selected = "", items, message = items.Length == 0 ? "No Visual Studio Code installation was found." : null };

    private static object Stable => new { id = StableId, name = "Visual Studio Code", path = "/Applications/Visual Studio Code.app", available = true, supported = true, message = (string?)null };

    [Fact]
    public void RescanListsEditorsAndFolderSupport()
    {
        var api = new FakeApi()
            .On("GET", "/api/terminals", new
            {
                platform = "Linux",
                @default = "x-terminal-emulator",
                selected = "",
                terminals = new object[]
                {
                    new { id = "x-terminal-emulator", name = "System default", available = true, close = "OnExit", folderSupported = false, message = "System default is not supported for Open in Terminal; choose another terminal in Settings." },
                    new { id = "konsole", name = "Konsole", available = true, close = "OnExit", folderSupported = true, message = (string?)null },
                },
            })
            .On("GET", "/api/editors", Editors(Stable));
        var console = new FakeConsoleInteraction([], [SettingsMenu.RescanTerminals, SettingsMenu.Back]);

        new SettingsMenu(SettingsTestDependencies.Create(_folder)).Run(CliSessions.Create(api, console));

        Assert.Single(api.Sent("GET", "/api/editors"));
        Assert.Contains(console.StatusMessages, m => m.Contains("System default (x-terminal-emulator, no Open in Terminal)"));
        Assert.Contains(console.StatusMessages, m => m.Contains($"VS Code installs: Visual Studio Code [{StableId}]"));
    }

    [Fact]
    public void RescanWithNoVsCodeShowsTheServiceMessage()
    {
        var api = new FakeApi()
            .On("GET", "/api/terminals", new { platform = "MacOS", @default = "terminal", selected = "", terminals = new[] { new { id = "terminal", name = "Terminal", available = true } } })
            .On("GET", "/api/editors", Editors());
        var console = new FakeConsoleInteraction([], [SettingsMenu.RescanTerminals, SettingsMenu.Back]);

        new SettingsMenu(SettingsTestDependencies.Create(_folder)).Run(CliSessions.Create(api, console));

        Assert.Contains("No Visual Studio Code installation was found.", console.StatusMessages);
    }

    [Fact]
    public void EditorFieldListsInstallsAndSavesChoice()
    {
        var settings = SettingsTestData.Settings();
        settings["editor"]!["vsCode"]!["id"] = "";
        var api = SettingsTestData.Api(settings).On("GET", "/api/editors", Editors(Stable));
        var console = new FakeConsoleInteraction([]);
        console.EnqueueFieldEdit(new Dictionary<string, string> { [SettingsGroups.VsCode] = StableId });

        var outcome = new SettingsEditor(CliSessions.Create(api, console), () => null).EditGroup(SettingsGroups.Containing(SettingsGroups.VsCode));

        Assert.True(outcome.Saved);
        Assert.Contains(console.StatusMessages, m => m.Contains($"VS Code installs: Visual Studio Code [{StableId}]"));
        Assert.Equal(StableId, SettingsTestData.LastPut(api)["editor"]!["vsCode"]!["id"]!.GetValue<string>());
        Assert.DoesNotContain(SettingsGroups.VsCode, outcome.RestartPaths);
    }

    /// <summary>PR #16 review nit (R5.2): the field is a choice of the installs found now; anything else is refused before a save.</summary>
    [Fact]
    public void EditorFieldOnlyAcceptsAnInstallFoundNow()
    {
        var settings = SettingsTestData.Settings();
        settings["editor"]!["vsCode"]!["id"] = "";
        var api = SettingsTestData.Api(settings).On("GET", "/api/editors", Editors(Stable));
        var console = new FakeConsoleInteraction([]);
        console.EnqueueFieldEdit(new Dictionary<string, string> { [SettingsGroups.VsCode] = "vscode:/nowhere" });
        console.EnqueueFieldEdit(new Dictionary<string, string>(), saved: false); // the form comes back; the operator cancels

        var outcome = new SettingsEditor(CliSessions.Create(api, console), () => null).EditGroup(SettingsGroups.Containing(SettingsGroups.VsCode));

        Assert.False(outcome.Saved);
        Assert.Contains(console.StatusMessages, m => m.Contains($"must be one of: (empty), {StableId}"));
        Assert.Empty(api.Sent("PUT", "/api/settings"));
    }

    [Fact]
    public void RefusedEditorChoiceShowsTheServiceReason()
    {
        // The install vanished between the listing and the save: the service's refusal is shown.
        const string reason = "Visual Studio Code install 'vscode:/Applications/Visual Studio Code.app' is not detected on this computer, so it was not saved.";
        var settings = SettingsTestData.Settings();
        settings["editor"]!["vsCode"]!["id"] = "";
        var api = SettingsTestData.Api(settings).On("GET", "/api/editors", Editors(Stable)).On("PUT", "/api/settings", new { error = reason }, HttpStatusCode.BadRequest);
        var console = new FakeConsoleInteraction([]);
        console.EnqueueFieldEdit(new Dictionary<string, string> { [SettingsGroups.VsCode] = StableId });

        new SettingsEditor(CliSessions.Create(api, console), () => null).EditGroup(SettingsGroups.Containing(SettingsGroups.VsCode));

        Assert.Contains(console.StatusMessages, m => m.Contains(reason));
    }
}
