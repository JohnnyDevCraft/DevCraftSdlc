using DevCraft.Cli.Navigation;
using Terminal.Gui.Input;

namespace DevCraft.Cli.Tests.Beta12;

public sealed class NavigableListTests
{
    [Fact]
    public void FakeReturnsScriptedIntentsAndIds()
    {
        var console = new FakeConsoleInteraction([]);
        console.EnqueueNavigation(NavigationIntent.Open, "b");
        console.EnqueueNavigation(NavigationIntent.Refresh);

        var options = new NavigationListOptions("Board", [new NavigationItem("a", "First"), new NavigationItem("b", "Second")]);
        var first = console.NavigateList(options);
        var second = console.NavigateList(options);
        var third = console.NavigateList(options);

        Assert.Equal(new NavigationResult(NavigationIntent.Open, "b"), first);
        Assert.Equal(NavigationIntent.Refresh, second.Intent);
        Assert.Equal(NavigationIntent.Back, third.Intent);
        Assert.Equal(3, console.NavigationOptions.Count);
    }
}

public sealed class TerminalGuiNavigableListKeyTests
{
    [Fact]
    public void SpaceAndEnterOpen()
    {
        Assert.Equal(NavigationIntent.Open, TerminalGuiNavigableList.IntentFor(Key.Space));
        Assert.Equal(NavigationIntent.Open, TerminalGuiNavigableList.IntentFor(Key.Enter));
    }

    [Fact]
    public void EscGoesBack() => Assert.Equal(NavigationIntent.Back, TerminalGuiNavigableList.IntentFor(Key.Esc));

    [Fact]
    public void RAndF5Refresh()
    {
        Assert.Equal(NavigationIntent.Refresh, TerminalGuiNavigableList.IntentFor(Key.R));
        Assert.Equal(NavigationIntent.Refresh, TerminalGuiNavigableList.IntentFor(Key.F5));
    }

    [Fact]
    public void TToggles() => Assert.Equal(NavigationIntent.Toggle, TerminalGuiNavigableList.IntentFor(Key.T));

    [Fact]
    public void SlashFiltersAndNCreates()
    {
        Assert.Equal(NavigationIntent.Filter, TerminalGuiNavigableList.IntentFor(new Key('/')));
        Assert.Equal(NavigationIntent.New, TerminalGuiNavigableList.IntentFor(Key.N));
    }

    [Fact]
    public void ArrowsAreLeftToTheList()
    {
        Assert.Null(TerminalGuiNavigableList.IntentFor(Key.CursorDown));
        Assert.Null(TerminalGuiNavigableList.IntentFor(Key.CursorUp));
    }
}
