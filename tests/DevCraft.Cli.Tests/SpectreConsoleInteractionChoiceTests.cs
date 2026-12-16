using DevCraft.Cli;
using Spectre.Console;

namespace DevCraft.Cli.Tests;

/// <summary>
/// WI-151 review iteration 2, B1: picker choices are operator data, not Spectre markup. Held-record labels end in
/// <c>[HoldKind, attempts]</c> and distinct labels add <c>[shortkey]</c>; both must render and come back unchanged instead of
/// throwing "malformed markup" and ending the CLI.
/// </summary>
[Collection("Console header")]
public sealed class SpectreConsoleInteractionChoiceTests : IDisposable
{
    private readonly IAnsiConsole _previous = AnsiConsole.Console;
    private readonly StringWriter _output = new();

    [Theory]
    [InlineData(1, "Spec [aaaaaaaa]")]
    [InlineData(2, "X [Rejected, 3 attempts]")]
    public void SelectReturnsBracketedChoiceUnchanged(int downs, string expected)
    {
        AnsiConsole.Console = new ScriptedAnsiConsole(_output, [.. Enumerable.Repeat(ConsoleKey.DownArrow, downs), ConsoleKey.Enter]);

        var chosen = new SpectreConsoleInteraction().Select("Retry which record? [x]", ["Back", "Spec [aaaaaaaa]", "X [Rejected, 3 attempts]"]);

        Assert.Equal(expected, chosen);
        Assert.Contains("X [Rejected, 3 attempts]", _output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void SelectManyReturnsBracketedChoicesUnchanged()
    {
        AnsiConsole.Console = new ScriptedAnsiConsole(_output, ConsoleKey.Spacebar, ConsoleKey.DownArrow, ConsoleKey.Spacebar, ConsoleKey.Enter);

        var chosen = new SpectreConsoleInteraction().SelectMany("Which?", ["Shop [3f2a9b1c]", "Shop [88888888]", "Plain"]);

        Assert.Equal(["Shop [3f2a9b1c]", "Shop [88888888]"], chosen);
    }

    public void Dispose()
    {
        AnsiConsole.Console = _previous;
        CliHeaderContextCache.Initialize(Environment.CurrentDirectory);
    }
}
