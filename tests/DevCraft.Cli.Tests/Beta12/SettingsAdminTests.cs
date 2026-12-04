using DevCraft.Cli.Settings;

namespace DevCraft.Cli.Tests.Beta12;

/// <summary>Beta 12 TEST-064: rescans, desktop instructions, imports and Edit Soul from DevCraft Settings.</summary>
public sealed class SettingsAdminTests : IDisposable
{
    private readonly string _folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "devcraft-settings-admin-" + Guid.NewGuid().ToString("N"))).FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private SettingsMenu Menu() => new(SettingsTestDependencies.Create(_folder));

    [Fact]
    public void RescansCallEndpoints()
    {
        var api = new FakeApi()
            .On("POST", "/api/agent-systems/scan", new { found = new[] { "Claude", "Codex" }, missing = new[] { "Gemini" } })
            .On("GET", "/api/terminals", new
            {
                platform = "MacOS",
                @default = "terminal",
                selected = "",
                terminals = new[] { new { id = "terminal", name = "Terminal", available = true }, new { id = "kitty", name = "kitty", available = false } },
            });
        var console = new FakeConsoleInteraction([], [SettingsMenu.RescanAgents, SettingsMenu.RescanTerminals, SettingsMenu.Back]);

        Menu().Run(CliSessions.Create(api, console));

        Assert.Single(api.Sent("POST", "/api/agent-systems/scan"));
        Assert.Single(api.Sent("GET", "/api/terminals"));
        Assert.Contains("Found: Claude, Codex · Missing: Gemini", console.StatusMessages);
        Assert.Contains(console.StatusMessages, m => m.Contains("Terminal (terminal)") && !m.Contains("kitty (kitty)"));
    }

    [Fact]
    public void DesktopInstructionsShownAndWritable()
    {
        var api = new FakeApi().On("GET", "/api/agent-instructions", new
        {
            text = "DevCraft desktop instructions text",
            mcp = new { command = "/usr/local/bin/devcraft", arguments = new[] { "mcp" }, json = "{\"mcpServers\":{}}", codexToml = "[mcp_servers.devcraft]" },
        });
        var instructions = Path.Combine(_folder, "instructions.md");
        var json = Path.Combine(_folder, "mcp.json");
        var toml = Path.Combine(_folder, "codex.toml");
        var console = new FakeConsoleInteraction([],
        [
            SettingsMenu.DesktopInstructions,
            AgentInstructionsScreen.WriteText, AgentInstructionsScreen.WriteJson, AgentInstructionsScreen.WriteToml, AgentInstructionsScreen.Back,
            SettingsMenu.Back,
        ]);
        console.EnqueueValueEdit(instructions);
        console.EnqueueValueEdit(json);
        console.EnqueueValueEdit(toml);

        Menu().Run(CliSessions.Create(api, console));

        Assert.Contains("DevCraft desktop instructions text", console.StatusMessages);
        Assert.Contains("{\"mcpServers\":{}}", console.StatusMessages);
        Assert.Contains("[mcp_servers.devcraft]", console.StatusMessages);
        Assert.Equal("DevCraft desktop instructions text", File.ReadAllText(instructions));
        Assert.Equal("{\"mcpServers\":{}}", File.ReadAllText(json));
        Assert.Equal("[mcp_servers.devcraft]", File.ReadAllText(toml));
        Assert.Empty(console.AskPrompts);
        Assert.Equal(["", "", "~/.codex/config.toml"], console.ValueEditInitialValues);
    }

    [Fact]
    public void ExistingFileNotOverwrittenWithoutConsent()
    {
        var api = new FakeApi().On("GET", "/api/agent-instructions", new { text = "new text", mcp = (object?)null });
        var target = Path.Combine(_folder, "keep.md");
        File.WriteAllText(target, "old");
        var console = new FakeConsoleInteraction([], [SettingsMenu.DesktopInstructions, AgentInstructionsScreen.WriteText, "No", AgentInstructionsScreen.Back, SettingsMenu.Back]);
        console.EnqueueValueEdit(target);

        Menu().Run(CliSessions.Create(api, console));

        Assert.Equal("old", File.ReadAllText(target));
    }

    [Fact]
    public void ImportsReachableFromSettings()
    {
        var console = new FakeConsoleInteraction([], [SettingsMenu.ImportLibraryFolder, SettingsMenu.ImportLibraryUrl, SettingsMenu.ImportSituationLogs, SettingsMenu.Back]);
        var session = CliSessions.Create(new FakeApi(), console);
        List<string> opened = [];
        session.Screens.ImportLibraryFolder = _ => opened.Add("folder");
        session.Screens.ImportLibraryUrl = _ => opened.Add("url");
        session.Screens.ImportSituationLogs = _ => opened.Add("situation");

        Menu().Run(session);

        Assert.Equal(["folder", "url", "situation"], opened);
        Assert.Contains(SettingsMenu.ImportLibraryFolder, SettingsMenu.Entries);
        Assert.Contains(SettingsMenu.ImportLibraryUrl, SettingsMenu.Entries);
        Assert.Contains(SettingsMenu.ImportSituationLogs, SettingsMenu.Entries);
    }

    [Fact]
    public void EditSoulStillAvailable()
    {
        var console = new FakeConsoleInteraction([], [SettingsMenu.EditSoul, SettingsMenu.Back]);

        Menu().Run(CliSessions.Create(new FakeApi(), console));

        Assert.Contains(console.ValueEditTitles, t => t.StartsWith("Edit Soul", StringComparison.Ordinal));
        Assert.Contains("Soul was not changed.", console.StatusMessages);
    }

    [Fact]
    public void MenuIsRegisteredAsDevCraftSettings()
    {
        Assert.IsType<SettingsMenu>(Menus.MainMenuSections.Create()[Menus.MainMenu.Settings]);
    }
}
