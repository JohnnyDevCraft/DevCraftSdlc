using DevCraft.Core.Automation;

namespace DevCraft.Core.Tests;

/// <summary>
/// A terminal choice is checked only when it changes (Spec R3.6, TASK-033): empty (the platform default) is always
/// accepted, a new choice must be a terminal detected on this computer, and an unchanged choice is left alone so a
/// settings save never fails because a terminal was uninstalled later.
/// </summary>
public class TerminalChoiceTests
{
    private static readonly TerminalProbe Probe = new(name => name is "gnome-terminal" or "ptyxis", _ => false, "/home/u", null);

    private static IReadOnlyList<(TerminalEntry Entry, bool Available)> Linux() => TerminalCatalog.Discover(TerminalPlatform.Linux, Probe);

    [Theory]
    [InlineData(null, null)]
    [InlineData("", "")]
    [InlineData("kitty", "")]
    [InlineData("kitty", null)]
    [InlineData(null, "ptyxis")]
    [InlineData("", "gnome-terminal")]
    [InlineData("no-such-terminal", "no-such-terminal")]
    [InlineData("kitty", "kitty")]
    public void Accepted(string? previous, string? next)
    {
        Assert.Null(TerminalChoice.Validate(previous, next, Linux()));
    }

    [Theory]
    [InlineData(null, "kitty")]
    [InlineData("ptyxis", "no-such-terminal")]
    public void Refused_ListsWhatIsDetected(string? previous, string next)
    {
        var error = TerminalChoice.Validate(previous, next, Linux());

        Assert.NotNull(error);
        Assert.Contains($"'{next}'", error);
        Assert.Contains("gnome-terminal", error);
        Assert.Contains("ptyxis", error);
        Assert.DoesNotContain("konsole", error);
    }
}
