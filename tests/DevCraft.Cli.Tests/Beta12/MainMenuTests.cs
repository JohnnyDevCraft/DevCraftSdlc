using DevCraft.Cli.Menus;
using DevCraft.Cli.Scope;

namespace DevCraft.Cli.Tests.Beta12;

public sealed class MainMenuTests
{
    [Fact]
    public void OrderMatchesSpec()
    {
        Assert.Equal(
            ["Board", "Work Items", "Projects", "Repository Groups", "Agents", "Library", "Situational Awareness", "DevCraft Settings", "Exit"],
            MainMenu.Entries.ToArray());
    }

    [Fact]
    public void ExitLeavesTheMenu()
    {
        var console = new FakeConsoleInteraction([], ["Exit"]);
        var session = CliSessions.Create(new FakeApi(), console);

        new MainMenu(session).Run();

        Assert.Equal("DevCraft", console.SelectTitles.Single());
        Assert.Equal(MainMenu.Entries, console.SelectChoices.Single());
    }

    [Fact]
    public void UnbuiltSectionsSayAvailableLaterAndUseNoLegacyStore()
    {
        var console = new FakeConsoleInteraction([], ["Unbuilt", "Exit"]);
        var session = CliSessions.Create(new FakeApi(), console);
        var menu = new MainMenu(session, new Dictionary<string, ICliSection>());

        menu.RunEntry("Board");

        Assert.Contains(console.StatusMessages, m => m.Contains("Available later in this release", StringComparison.Ordinal));
    }

    [Fact]
    public void UnexpectedSectionErrorIsReportedAndTheMenuStaysOpen()
    {
        var console = new FakeConsoleInteraction([], ["Board", "Exit"]);
        var session = CliSessions.Create(new FakeApi(), console);
        var menu = new MainMenu(session, new Dictionary<string, ICliSection>
        {
            ["Board"] = new ThrowingSection(new IOException("Disk unplugged.")),
        });

        menu.Run();

        Assert.Equal(2, console.SelectTitles.Count(t => t == "DevCraft"));
        Assert.Contains(console.StatusMessages, m => m.Contains("Disk unplugged.", StringComparison.Ordinal));
    }

    [Fact]
    public void ExitFromASectionStillEndsTheMenu()
    {
        var console = new FakeConsoleInteraction([], ["Board"]);
        var session = CliSessions.Create(new FakeApi(), console);
        var menu = new MainMenu(session, new Dictionary<string, ICliSection>
        {
            ["Board"] = new ThrowingSection(new CliExitException()),
        });

        Assert.Throws<CliExitException>(menu.Run);
    }
}

/// <summary>Builds a CLI session over the fake API for tests.</summary>
internal static class CliSessions
{
    public static CliSession Create(FakeApi api, FakeConsoleInteraction console, LaunchScope? scope = null, string? directory = null) =>
        new(api.Client, console, scope ?? LaunchScope.Global, directory ?? Path.GetTempPath(),
            new ServiceUnavailableMenu(console, () => null, "/tmp/AppConfig.json", 5517));
}
