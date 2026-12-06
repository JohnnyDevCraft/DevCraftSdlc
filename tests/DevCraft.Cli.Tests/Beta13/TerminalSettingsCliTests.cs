using System.Net;
using DevCraft.Cli.Settings;
using DevCraft.Cli.Tests.Beta12;

namespace DevCraft.Cli.Tests.Beta13;

/// <summary>
/// The CLI shows what happens to each terminal's window when a run ends, and the service's reason when it refuses a
/// terminal choice (Spec R3.4, R3.6, TASK-035, TEST-037).
/// </summary>
public sealed class TerminalSettingsCliTests : IDisposable
{
    private readonly string _folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "devcraft-terminal-cli-" + Guid.NewGuid().ToString("N"))).FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void RescanTerminals_LabelsWindowsThatMayStayOpen()
    {
        var api = new FakeApi().On("GET", "/api/terminals", new
        {
            platform = "MacOS",
            @default = "terminal",
            selected = "",
            terminals = new[]
            {
                new { id = "terminal", name = "Terminal", available = true, close = "Limited" },
                new { id = "kitty", name = "kitty", available = true, close = "OnExit" },
            },
        });
        var console = new FakeConsoleInteraction([], [SettingsMenu.RescanTerminals, SettingsMenu.Back]);

        new SettingsMenu(SettingsTestDependencies.Create(_folder)).Run(CliSessions.Create(api, console));

        Assert.Contains(console.StatusMessages, m => m.Contains("Terminal (terminal, window may stay open)") && m.Contains("kitty (kitty)"));
    }

    [Fact]
    public void RefusedTerminalChoice_ShowsTheServiceReason_AndNoSavedMessage()
    {
        const string reason = "Terminal 'kitty' is not detected on this computer, so it was not saved. Detected terminals: terminal.";
        var api = SettingsTestData.Api().On("PUT", "/api/settings", new { error = reason }, HttpStatusCode.BadRequest);
        var console = new FakeConsoleInteraction([]);
        console.EnqueueFieldEdit(new Dictionary<string, string> { [SettingsGroups.DefaultTerminal] = "kitty" });

        new SettingsEditor(CliSessions.Create(api, console), () => null).EditGroup(SettingsGroups.Containing(SettingsGroups.DefaultTerminal));

        Assert.Contains(console.StatusMessages, m => m.Contains(reason));
        Assert.DoesNotContain(console.StatusMessages, m => m.StartsWith("Settings saved", StringComparison.Ordinal));
    }
}
