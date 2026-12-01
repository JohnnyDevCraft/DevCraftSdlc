using DevCraft.Core.Domain;
using DevCraft.Core.Watchers;

namespace DevCraft.Core.Tests;

internal sealed class FakeTrelloApi : ITrelloApi
{
    public TrelloMember Member { get; set; } = new("m1", "operator", "The Operator");
    public bool RejectToken { get; set; }
    public List<TrelloBoard> Boards { get; } = [new("B1", "DevCraft"), new("B2", "Home")];
    public List<TrelloList> Lists { get; } = [new("L-new", "Incoming"), new("L-done", "Imported")];
    public Dictionary<string, List<TrelloCard>> Cards { get; } = new() { ["L-new"] = [], ["L-done"] = [] };
    public List<(string Card, string List)> Moves { get; } = [];
    public List<string> ListRequests { get; } = [];
    public bool FailMoves { get; set; }
    public bool BoardMissing { get; set; }

    public Task<TrelloMember> GetMemberAsync(CancellationToken cancellationToken = default) =>
        RejectToken ? throw new HttpRequestException("401 invalid token") : Task.FromResult(Member);

    public Task<IReadOnlyList<TrelloBoard>> GetBoardsAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<TrelloBoard>>(Boards);

    public Task<IReadOnlyList<TrelloList>> GetListsAsync(string boardId, CancellationToken cancellationToken = default)
    {
        ListRequests.Add(boardId);
        return BoardMissing ? throw new HttpRequestException("404 board not found") : Task.FromResult<IReadOnlyList<TrelloList>>(Lists);
    }

    public Task<IReadOnlyList<TrelloCard>> GetCardsAsync(string listId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<TrelloCard>>(Cards[listId].ToList());

    public List<(string Card, string Text)> Comments { get; } = [];

    public Task CommentAsync(string cardId, string text, CancellationToken cancellationToken = default)
    {
        Comments.Add((cardId, text));
        return Task.CompletedTask;
    }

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
    private static TrelloWatcher Watcher(bool autoReady = false) => new()
    {
        BoardId = "B1",
        BoardName = "DevCraft",
        IntakeListId = "L-new",
        IntakeListName = "Incoming",
        ImportedListId = "L-done",
        ImportedListName = "Imported",
        AutoReady = autoReady,
    };

    private static TrelloCard Card(string id = "C1", params string[] labels) =>
        new(id, "AbCd1234", "Login page", "Users sign in.", "https://trello.com/c/AbCd1234", labels.Length == 0 ? ["DevCraft"] : labels);

    /// <summary>A database with the Projects card labels can name.</summary>
    private static DevCraft.Core.Data.DevCraftDbContext Context(TestDirectory directory)
    {
        var db = directory.CreateContext();
        db.Projects.AddRange(
            new Project { Name = "DevCraft", RemoteRepoUrl = "https://example.test/devcraft" },
            new Project { Name = "DevCraft.Watcher", RemoteRepoUrl = "https://example.test/watcher" });
        db.SaveChanges();
        return db;
    }

    [Fact]
    public async Task Poll_NewCard_ImportsAsFullAutomationAndMovesIt()
    {
        using var directory = new TestDirectory();
        using var db = Context(directory);
        var api = new FakeTrelloApi();
        api.Cards["L-new"].Add(Card());

        var result = await new TrelloCardImporter(db, new FakeClock()).PollAsync(Watcher(), api);

        Assert.Null(result.Error);
        Assert.Equal(1, result.Imported);
        Assert.Equal(["B1"], api.ListRequests);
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
    public async Task Poll_MoveFails_DoesNotDuplicateOnNextPoll()
    {
        using var directory = new TestDirectory();
        using var db = Context(directory);
        var api = new FakeTrelloApi { FailMoves = true };
        api.Cards["L-new"].Add(Card());
        var importer = new TrelloCardImporter(db, new FakeClock());

        var first = await importer.PollAsync(Watcher(), api);
        api.FailMoves = false;
        var second = await importer.PollAsync(Watcher(), api);

        Assert.Contains("401", first.Error);
        Assert.Single(db.WorkItems);
        Assert.Equal(0, second.Imported);
        Assert.Equal(1, second.Moved);
    }

    [Fact]
    public async Task Poll_IntakeListGone_ReportsListByNameAndImportsNothing()
    {
        using var directory = new TestDirectory();
        using var db = Context(directory);
        var api = new FakeTrelloApi();
        api.Lists.RemoveAll(l => l.Id == "L-new");

        var result = await new TrelloCardImporter(db, new FakeClock()).PollAsync(Watcher(), api);

        Assert.Contains("Incoming", result.Error);
        Assert.Contains("DevCraft", result.Error);
        Assert.Empty(db.WorkItems);
    }

    [Fact]
    public async Task Poll_ImportedListGone_ReportsAndImportsNothing()
    {
        using var directory = new TestDirectory();
        using var db = Context(directory);
        var api = new FakeTrelloApi();
        api.Cards["L-new"].Add(Card());
        api.Lists.RemoveAll(l => l.Id == "L-done");

        var result = await new TrelloCardImporter(db, new FakeClock()).PollAsync(Watcher(), api);

        Assert.Contains("Imported", result.Error);
        Assert.Empty(db.WorkItems);
    }

    [Fact]
    public async Task Poll_BoardGone_ReportsError()
    {
        using var directory = new TestDirectory();
        using var db = Context(directory);

        var result = await new TrelloCardImporter(db, new FakeClock()).PollAsync(Watcher(), new FakeTrelloApi { BoardMissing = true });

        Assert.Contains("404", result.Error);
        Assert.Empty(db.WorkItems);
    }

    [Fact]
    public void Watcher_Defaults()
    {
        var watcher = new TrelloWatcher();

        Assert.False(watcher.AutoReady);
        Assert.Equal(60, watcher.IntervalSeconds);
        Assert.Equal(15, TrelloWatcher.MinimumIntervalSeconds);
    }

    [Fact]
    public void Watchers_AreStoredInTheDatabase()
    {
        using var directory = new TestDirectory();
        using (var db = directory.CreateContext())
        {
            db.TrelloWatchers.Add(Watcher(autoReady: true));
            db.SaveChanges();
        }

        using (var db = directory.CreateContext())
        {
            var stored = db.TrelloWatchers.Single();
            Assert.Equal("Incoming", stored.IntakeListName);
            Assert.Equal("L-done", stored.ImportedListId);
            Assert.True(stored.AutoReady);
        }
    }

    [Fact]
    public async Task Poll_LinksProjectsFromLabels_IgnoringCaseAndSpaces()
    {
        using var directory = new TestDirectory();
        using var db = Context(directory);
        var api = new FakeTrelloApi();
        api.Cards["L-new"].Add(Card("C1", " devcraft ", "DEVCRAFT.WATCHER"));

        var result = await new TrelloCardImporter(db, new FakeClock()).PollAsync(Watcher(), api);

        Assert.Equal(1, result.Imported);
        var links = db.WorkItemProjects.Where(p => p.WorkItemId == db.WorkItems.Single().Id).ToList();
        Assert.Equal(2, links.Count);
        Assert.All(links, l => Assert.True(l.Writes));
        Assert.All(links, l => Assert.Equal(ProjectLinkSource.Operator, l.AddedBy));
    }

    [Fact]
    public async Task Poll_IgnoresUnmatchedLabelsWhenOneMatches()
    {
        using var directory = new TestDirectory();
        using var db = Context(directory);
        var api = new FakeTrelloApi();
        api.Cards["L-new"].Add(Card("C1", "DevCraft", "urgent"));

        await new TrelloCardImporter(db, new FakeClock()).PollAsync(Watcher(), api);

        var link = Assert.Single(db.WorkItemProjects);
        Assert.Equal("DevCraft", db.Projects.Single(p => p.Id == link.ProjectId).Name);
    }

    [Fact]
    public async Task Poll_AutoReadyMarksReadyAfterLinking()
    {
        using var directory = new TestDirectory();
        using var db = Context(directory);
        var api = new FakeTrelloApi();
        api.Cards["L-new"].Add(Card());

        await new TrelloCardImporter(db, new FakeClock()).PollAsync(Watcher(autoReady: true), api);

        Assert.Equal(WorkItemStatus.Ready, db.WorkItems.Single().Status);
        Assert.Single(db.WorkItemProjects);
    }

    [Fact]
    public async Task Poll_NoMatchingLabel_CommentsOnceAndLeavesCard()
    {
        using var directory = new TestDirectory();
        using var db = Context(directory);
        var api = new FakeTrelloApi();
        api.Cards["L-new"].Add(Card("C1", "urgent"));
        var watcher = Watcher();
        var importer = new TrelloCardImporter(db, new FakeClock());

        var first = await importer.PollAsync(watcher, api);
        var second = await importer.PollAsync(watcher, api);

        Assert.Equal(0, first.Imported);
        Assert.Equal(1, first.Failed);
        Assert.Equal(1, second.Failed);
        Assert.Empty(db.WorkItems);
        Assert.Empty(api.Moves);
        var comment = Assert.Single(api.Comments);
        Assert.Equal(("C1", "DevCraft: no label matches a Project. Add a label named after a Project."), comment);
        Assert.Single(db.TrelloCardFailures);
    }

    [Fact]
    public async Task Poll_ImportsAfterLabelAdded_ClearsFailure()
    {
        using var directory = new TestDirectory();
        using var db = Context(directory);
        var api = new FakeTrelloApi();
        api.Cards["L-new"].Add(Card("C1", "urgent"));
        var watcher = Watcher();
        var importer = new TrelloCardImporter(db, new FakeClock());
        await importer.PollAsync(watcher, api);

        api.Cards["L-new"].Clear();
        api.Cards["L-new"].Add(Card("C1", "urgent", "DevCraft"));
        var result = await importer.PollAsync(watcher, api);

        Assert.Equal(1, result.Imported);
        Assert.Equal(0, result.Failed);
        Assert.Empty(db.TrelloCardFailures);
        Assert.Single(api.Comments);
    }
}

public class TrelloHttpApiTests
{
    private sealed class Handler(string response) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent(response) });
        }
    }

    [Fact]
    public async Task GetCards_ReadsLabels()
    {
        var handler = new Handler("""[{"id":"C1","shortLink":"s","name":"N","desc":null,"shortUrl":"u","labels":[{"id":"x","name":"DevCraft","color":"green"},{"id":"y","name":"","color":"red"}]}]""");
        var api = new TrelloHttpApi(new HttpClient(handler), "k", "t");

        var card = Assert.Single(await api.GetCardsAsync("L1"));

        Assert.Equal(["DevCraft", ""], card.Labels);
        Assert.Contains("labels", handler.Requests.Single().RequestUri!.Query);
    }

    [Fact]
    public async Task Comment_PostsText()
    {
        var handler = new Handler("{}");
        var api = new TrelloHttpApi(new HttpClient(handler), "k", "t");

        await api.CommentAsync("C1", "Hello & bye");

        var request = handler.Requests.Single();
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("/1/cards/C1/actions/comments", request.RequestUri!.AbsolutePath);
        Assert.Contains("text=Hello%20%26%20bye", request.RequestUri.Query);
    }
}
