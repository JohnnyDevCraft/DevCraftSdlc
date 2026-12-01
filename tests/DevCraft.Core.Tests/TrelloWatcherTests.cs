using DevCraft.Core.Configuration;
using DevCraft.Core.Domain;
using DevCraft.Core.Watchers;

namespace DevCraft.Core.Tests;

internal sealed class FakeTrelloApi : ITrelloApi
{
    public List<TrelloList> Lists { get; } = [new("L-new", "Incoming"), new("L-done", "Imported")];
    public Dictionary<string, List<TrelloCard>> Cards { get; } = new() { ["L-new"] = [], ["L-done"] = [] };
    public List<(string Card, string List)> Moves { get; } = [];
    public bool FailMoves { get; set; }

    public Task<IReadOnlyList<TrelloList>> GetListsAsync(string board, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<TrelloList>>(Lists);

    public Task<IReadOnlyList<TrelloCard>> GetCardsAsync(string listId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<TrelloCard>>(Cards[listId].ToList());

    public Task MoveCardAsync(string cardId, string listId, CancellationToken cancellationToken = default)
    {
        if (FailMoves)
        {
            throw new HttpRequestException("401 unauthorized");
        }

        Moves.Add((cardId, listId));
        var card = Cards.Values.SelectMany(c => c).First(c => c.Id == cardId);
        foreach (var list in Cards.Values)
        {
            list.Remove(card);
        }

        Cards[listId].Add(card);
        return Task.CompletedTask;
    }
}

public class TrelloWatcherTests
{
    private static TrelloWatcherSettings Settings(bool autoReady = false) => new()
    {
        Name = "Inbox",
        Board = "https://trello.com/b/BoArD123/devcraft",
        SourceList = "Incoming",
        TargetList = "Imported",
        AutoReady = autoReady,
    };

    private static TrelloCard Card(string id = "C1") => new(id, "AbCd1234", "Login page", "Users sign in.", "https://trello.com/c/AbCd1234");

    [Fact]
    public async Task Poll_NewCard_ImportsAsFullAutomationAndMovesIt()
    {
        using var directory = new TestDirectory();
        using var db = directory.CreateContext();
        var api = new FakeTrelloApi();
        api.Cards["L-new"].Add(Card());

        var result = await new TrelloWatcher(db, new FakeClock()).PollAsync(Settings(), api);

        Assert.Null(result.Error);
        Assert.Equal(1, result.Imported);
        var item = db.WorkItems.Single();
        Assert.Equal("Login page", item.Name);
        Assert.Equal("Users sign in.", item.Description);
        Assert.Equal("AbCd1234", item.ExternalId);
        Assert.Equal("https://trello.com/c/AbCd1234", item.ExternalUrl);
        Assert.Equal(WorkItemSystem.Trello, item.System);
        Assert.Equal(AutomationLevel.Full, item.AutomationLevel);
        Assert.Equal(WorkItemStatus.Unapproved, item.Status);
        Assert.Equal([("C1", "L-done")], api.Moves);
    }

    [Fact]
    public async Task Poll_AutoReady_MarksReady()
    {
        using var directory = new TestDirectory();
        using var db = directory.CreateContext();
        var api = new FakeTrelloApi();
        api.Cards["L-new"].Add(Card());

        await new TrelloWatcher(db, new FakeClock()).PollAsync(Settings(autoReady: true), api);

        Assert.Equal(WorkItemStatus.Ready, db.WorkItems.Single().Status);
    }

    [Fact]
    public async Task Poll_MoveFails_DoesNotDuplicateOnNextPoll()
    {
        using var directory = new TestDirectory();
        using var db = directory.CreateContext();
        var api = new FakeTrelloApi { FailMoves = true };
        api.Cards["L-new"].Add(Card());
        var watcher = new TrelloWatcher(db, new FakeClock());

        var first = await watcher.PollAsync(Settings(), api);
        api.FailMoves = false;
        var second = await watcher.PollAsync(Settings(), api);

        Assert.Contains("401", first.Error);
        Assert.Single(db.WorkItems);
        Assert.Equal(0, second.Imported);
        Assert.Equal(1, second.Moved);
    }

    [Fact]
    public async Task Poll_UnknownList_ReportsError()
    {
        using var directory = new TestDirectory();
        using var db = directory.CreateContext();
        var settings = Settings();
        settings.SourceList = "Nope";

        var result = await new TrelloWatcher(db, new FakeClock()).PollAsync(settings, new FakeTrelloApi());

        Assert.Contains("Nope", result.Error);
        Assert.Empty(db.WorkItems);
    }

    [Theory]
    [InlineData("https://trello.com/b/BoArD123/devcraft", "BoArD123")]
    [InlineData("BoArD123", "BoArD123")]
    [InlineData("5f1e2d3c4b5a69788796a5b4", "5f1e2d3c4b5a69788796a5b4")]
    public void BoardKey_AcceptsUrlShortLinkOrId(string board, string expected)
    {
        Assert.Equal(expected, TrelloHttpApi.BoardKey(board));
    }

    [Fact]
    public void Settings_Defaults()
    {
        var settings = new TrelloWatcherSettings();

        Assert.True(settings.Enabled);
        Assert.False(settings.AutoReady);
        Assert.Equal(60, settings.IntervalSeconds);
        Assert.Equal("TRELLO_KEY", settings.ApiKeyVariable);
        Assert.Equal("TRELLO_TOKEN", settings.TokenVariable);
        Assert.Empty(new AppConfig().TrelloWatchers);
    }
}
