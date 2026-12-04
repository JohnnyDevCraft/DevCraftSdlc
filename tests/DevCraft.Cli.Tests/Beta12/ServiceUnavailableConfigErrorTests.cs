using DevCraft.Cli.Menus;

namespace DevCraft.Cli.Tests.Beta12;

/// <summary>S16: when AppConfig.json could not be read, recovery says so instead of silently pointing at the defaults.</summary>
public sealed class ServiceUnavailableConfigErrorTests
{
    private const string ParseError = "AppConfig.json is not valid JSON: '}' is invalid after a value. LineNumber: 3";

    [Fact]
    public void RecoveryShowsConfigError()
    {
        var console = new FakeConsoleInteraction([], ["Exit"]);

        new ServiceUnavailableMenu(console, () => null, "/data/AppConfig.json", 5517, ParseError).Recover("down");

        Assert.Contains(console.StatusMessages, m => m.Contains(ParseError, StringComparison.Ordinal));
    }

    [Fact]
    public void WhereSettingsLiveShowsConfigError()
    {
        var console = new FakeConsoleInteraction([], ["Where settings live", "Exit"]);

        new ServiceUnavailableMenu(console, () => null, "/data/AppConfig.json", 5517, ParseError).Recover("down");

        Assert.Contains(console.StatusMessages, m => m.Contains("/data/AppConfig.json", StringComparison.Ordinal) && m.Contains(ParseError, StringComparison.Ordinal));
    }
}
