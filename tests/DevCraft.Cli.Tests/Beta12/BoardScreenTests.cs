using DevCraft.Cli.Board;
using DevCraft.Cli.Navigation;
using DevCraft.Cli.Scope;
using DevCraft.Core.Domain;

namespace DevCraft.Cli.Tests.Beta12;

/// <summary>Beta 12 TEST-017: the Board as a navigable list of cards (R2.1 to R2.3, AN-04).</summary>
public sealed class BoardScreenTests
{
    private static BoardScreen Screen() => new(FeatureToolsForTests.Create().Tools);

    [Fact]
    public void ShowsBadges()
    {
        var running = BoardTestData.Card("Running one", FeatureStatus.Research, isActive: true, runRequested: true);
        var waiting = BoardTestData.Card("Waiting one", FeatureStatus.Planning, runRequested: true, waitingForOperator: true,
            waitingForCopy: true, noAgent: true, waitingForSlot: true, workItem: BoardTestData.WorkItem(7, "Seven"));
        var api = new FakeApi().On("GET", "/api/board", BoardTestData.Board([running, waiting]));
        var console = new FakeConsoleInteraction([]);

        Screen().Run(CliSessions.Create(api, console));

        var items = console.NavigationOptions.Single().Items;
        var first = items.Single(i => i.Id == running.Id.ToString()).Label;
        var second = items.Single(i => i.Id == waiting.Id.ToString()).Label;
        Assert.Contains("Running one", first);
        Assert.Contains("Research", first);
        Assert.Contains("Alpha", first);
        Assert.Contains("WI-1 Work item one", first);
        Assert.Contains("Running", first);
        Assert.DoesNotContain("Run requested", first);
        Assert.Contains("Run requested", second);
        Assert.Contains("Waiting for operator", second);
        Assert.Contains("Waiting for a working copy", second);
        Assert.Contains("No agent", second);
        Assert.Contains("Waiting for a slot", second);
        Assert.Contains("WI-7 Seven", second);
    }

    [Fact]
    public void ClosedToggleRefetchesWithIncludeClosed()
    {
        var api = new FakeApi()
            .On("GET", "/api/board", BoardTestData.Board([BoardTestData.Card("Open")]))
            .On("GET", "/api/board?includeClosed=true", BoardTestData.Board([BoardTestData.Card("Open"), BoardTestData.Card("Done", FeatureStatus.Complete)]));
        var console = new FakeConsoleInteraction([]);
        console.EnqueueNavigation(NavigationIntent.Toggle);
        console.EnqueueNavigation(NavigationIntent.Toggle);

        Screen().Run(CliSessions.Create(api, console));

        Assert.Equal(["/api/board", "/api/board?includeClosed=true", "/api/board"], api.Sent("GET", "/api/board").Select(r => r.Path).ToArray());
        Assert.Equal(2, console.NavigationOptions[1].Items.Count);
        Assert.Contains(console.NavigationOptions[1].Notes!, n => n.Contains("Complete and Canceled shown"));
    }

    [Fact]
    public void ProjectFilterStaysInsideScope()
    {
        var alpha = BoardTestData.Card("Alpha card", project: BoardTestData.Alpha);
        var beta = BoardTestData.Card("Beta card", project: BoardTestData.Beta);
        var api = new FakeApi()
            .On("GET", "/api/board", BoardTestData.Board([alpha, beta]))
            .On("GET", "/api/board?includeClosed=true", BoardTestData.Board([alpha, beta]));
        var console = new FakeConsoleInteraction([], [BoardScreen.FilterByProject, "Alpha"]);
        console.EnqueueNavigation(NavigationIntent.Filter);
        console.EnqueueNavigation(NavigationIntent.Toggle);

        Screen().Run(CliSessions.Create(api, console, new LaunchScope(BoardTestData.Alpha.Id, "Alpha")));

        Assert.All(console.NavigationOptions, options => Assert.Equal([alpha.Id.ToString()], options.Items.Select(i => i.Id).ToArray()));
        Assert.Equal(["Alpha", BoardScreen.Back], console.SelectChoices[1].ToArray());
    }

    [Fact]
    public void FilterNoteStaysWhenNothingMatches()
    {
        var alpha = BoardTestData.Card("Alpha card", project: BoardTestData.Alpha);
        var betaDone = BoardTestData.Card("Beta done", FeatureStatus.Complete, project: BoardTestData.Beta);
        var api = new FakeApi()
            .On("GET", "/api/board", BoardTestData.Board([alpha]))
            .On("GET", "/api/board?includeClosed=true", BoardTestData.Board([alpha, betaDone]));
        var console = new FakeConsoleInteraction([], [BoardScreen.FilterByProject, "Beta"]);
        console.EnqueueNavigation(NavigationIntent.Toggle);
        console.EnqueueNavigation(NavigationIntent.Filter);
        console.EnqueueNavigation(NavigationIntent.Toggle);

        Screen().Run(CliSessions.Create(api, console));

        var hidden = console.NavigationOptions[3];
        Assert.Empty(hidden.Items);
        Assert.Contains("Filter: project Beta (/ changes it)", hidden.Notes!);
    }

    [Fact]
    public void WorkItemFilter()
    {
        var one = BoardTestData.WorkItem(1, "One");
        var two = BoardTestData.WorkItem(2, "Two");
        var a = BoardTestData.Card("A", workItem: one);
        var b = BoardTestData.Card("B", workItem: two, project: BoardTestData.Beta);
        var c = BoardTestData.Card("C", workItem: two);
        var api = new FakeApi().On("GET", "/api/board", BoardTestData.Board([a, b, c]));
        var console = new FakeConsoleInteraction([], [BoardScreen.FilterByWorkItem, "WI-2 Two", BoardScreen.ClearFilters]);
        console.EnqueueNavigation(NavigationIntent.Filter);
        console.EnqueueNavigation(NavigationIntent.Filter);

        Screen().Run(CliSessions.Create(api, console));

        Assert.Equal(3, console.NavigationOptions[0].Items.Count);
        Assert.Equal(new[] { b.Id.ToString(), c.Id.ToString() }.Order(), console.NavigationOptions[1].Items.Select(i => i.Id).Order());
        Assert.Contains(console.NavigationOptions[1].Notes!, n => n.Contains("WI-2 Two"));
        Assert.Equal(3, console.NavigationOptions[2].Items.Count);
    }

    [Fact]
    public void SpaceOpensActions()
    {
        var card = BoardTestData.Card("Approve me", FeatureStatus.Approval, workingCopy: "/copies/a");
        var api = new FakeApi().On("GET", "/api/board", BoardTestData.Board([card]));
        var console = new FakeConsoleInteraction([], [CardMenu.Back]);
        console.EnqueueNavigation(NavigationIntent.Open, card.Id.ToString());

        Screen().Run(CliSessions.Create(api, console));

        var choices = console.SelectChoices.Single();
        Assert.Contains("Complete", choices);
        Assert.Contains("Return to Implementation", choices);
        Assert.Contains("Cancel", choices);
        Assert.Contains("Release working copy", choices);
        Assert.DoesNotContain("Run", choices);
        Assert.Equal(CardMenu.Back, choices[^1]);
        Assert.Equal(2, api.Sent("GET", "/api/board").Count());
    }

    [Fact]
    public void CardMenuFirstEntryOpensDetails()
    {
        var card = BoardTestData.Card("Detail me");
        var api = new FakeApi()
            .On("GET", "/api/board", BoardTestData.Board([card]))
            .On("GET", $"/api/features/{card.Id}", BoardTestData.Detail(card));
        var console = new FakeConsoleInteraction([], [CardMenu.OpenDetails, FeatureDetailScreen.Back]);
        console.EnqueueNavigation(NavigationIntent.Open, card.Id.ToString());

        Screen().Run(CliSessions.Create(api, console));

        Assert.Equal(CardMenu.OpenDetails, console.SelectChoices[0][0]);
        Assert.Single(api.Sent("GET", $"/api/features/{card.Id}"));
    }

    [Fact]
    public void ShowsLoopErrors()
    {
        var api = new FakeApi().On("GET", "/api/board", BoardTestData.Board([BoardTestData.Card()], "Repo X is dirty", "Agent Y failed"));
        var console = new FakeConsoleInteraction([]);

        Screen().Run(CliSessions.Create(api, console));

        var notes = console.NavigationOptions.Single().Notes!;
        Assert.Contains("Loop errors", notes);
        Assert.Contains(notes, n => n.Contains("Repo X is dirty"));
        Assert.Contains(notes, n => n.Contains("Agent Y failed"));
    }

    [Fact]
    public void ActionRefreshesTheBoard()
    {
        var card = BoardTestData.Card("Run me", FeatureStatus.Planning, waitingForOperator: true);
        var api = new FakeApi()
            .On("GET", "/api/board", BoardTestData.Board([card]))
            .On("POST", $"/api/features/{card.Id}/run", new { ok = true });
        var console = new FakeConsoleInteraction([], ["Run"]);
        console.EnqueueNavigation(NavigationIntent.Open, card.Id.ToString());

        Screen().Run(CliSessions.Create(api, console));

        Assert.Single(api.Sent("POST", $"/api/features/{card.Id}/run"));
        Assert.Contains("Run requested for Run me.", console.StatusMessages);
        Assert.Equal(2, api.Sent("GET", "/api/board").Count());
    }
}
