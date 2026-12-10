using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using DevCraft.Core.Secrets;
using DevCraft.Core.Watchers;

namespace DevCraft.Service.Tests;

public sealed class TestSecretStore : ISecretStore
{
    public Dictionary<string, string> Values { get; } = new(StringComparer.Ordinal);

    public string? Get(string name) => Values.GetValueOrDefault(name);

    public void Set(string name, string value) => Values[name] = value;

    public void Delete(string name) => Values.Remove(name);
}

public sealed class TestTrelloApi : ITrelloApi
{
    public List<TrelloBoard> Boards { get; } = [new("B1", "DevCraft"), new("B2", "Home")];
    public Dictionary<string, List<TrelloList>> Lists { get; } = new()
    {
        ["B1"] = [new("L1", "Incoming"), new("L2", "Imported"), new("L3", "Done")],
        ["B2"] = [new("H1", "Chores")],
    };

    public Task<TrelloMember> GetMemberAsync(CancellationToken cancellationToken = default) => Task.FromResult(new TrelloMember("m1", "operator", "Operator"));

    public Task<IReadOnlyList<TrelloBoard>> GetBoardsAsync(CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<TrelloBoard>>(Boards);

    public Task<IReadOnlyList<TrelloList>> GetListsAsync(string boardId, CancellationToken cancellationToken = default) =>
        Lists.TryGetValue(boardId, out var lists)
            ? Task.FromResult<IReadOnlyList<TrelloList>>(lists)
            : throw new HttpRequestException("404 board not found");

    /// <summary>Cards per list; empty unless a test adds some.</summary>
    public Dictionary<string, List<TrelloCard>> Cards { get; } = new();

    public Task<IReadOnlyList<TrelloCard>> GetCardsAsync(string listId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<TrelloCard>>(Cards.TryGetValue(listId, out var cards) ? cards.ToList() : []);

    public Task MoveCardAsync(string cardId, string listId, CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task CommentAsync(string cardId, string text, CancellationToken cancellationToken = default) => Task.CompletedTask;
}

public sealed class TestTrelloApiFactory(TestTrelloApi api) : ITrelloApiFactory
{
    public ITrelloApi Create(string key, string token) => api;
}

[Collection("Service")]
public class TrelloApiTests : IClassFixture<ServiceFactory>
{
    private const string Key = "0123456789abcdef0123456789abcdef";
    private const string Token = "ATTA0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
    private readonly ServiceFactory _factory;

    public TrelloApiTests(ServiceFactory factory)
    {
        _factory = factory;
        _factory.CreateClient().Dispose();
    }

    private void Connected()
    {
        _factory.Secrets.Values[TrelloConnection.ApiKeySecret] = Key;
        _factory.Secrets.Values[TrelloConnection.TokenSecret] = Token;
    }

    private static object NewWatcher(string board = "B1", string intake = "L1", string imported = "L2", int interval = 60, bool autoReady = false) =>
        new { boardId = board, intakeListId = intake, importedListId = imported, intervalSeconds = interval, autoReady };

    [Fact]
    public async Task ConnectFlow_StartThenCallback_SavesTokenInKeychainNotResponse()
    {
        _factory.Secrets.Values.Clear();
        var client = _factory.Authorized();

        var before = await client.GetFromJsonAsync<JsonObject>("/api/trello/connection");
        var start = await client.PostAsJsonAsync("/api/trello/connect", new { apiKey = Key });
        var url = (await start.Content.ReadFromJsonAsync<JsonObject>())!["authorizeUrl"]!.GetValue<string>();
        var returnUrl = new Uri(Uri.UnescapeDataString(url.Split("return_url=")[1]));

        var anonymous = _factory.CreateClient();
        var page = await anonymous.GetAsync(returnUrl.PathAndQuery);
        var html = await page.Content.ReadAsStringAsync();
        var complete = await anonymous.PostAsJsonAsync(returnUrl.PathAndQuery, new { token = Token });
        var after = await client.GetFromJsonAsync<JsonObject>("/api/trello/connection");

        Assert.False(before!["connected"]!.GetValue<bool>());
        Assert.Equal(HttpStatusCode.OK, start.StatusCode);
        Assert.Equal("/trello/callback/", returnUrl.AbsolutePath[..17]);
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.Contains("location.hash", html);
        Assert.Equal("no-referrer", page.Headers.GetValues("Referrer-Policy").Single());
        Assert.Equal(HttpStatusCode.OK, complete.StatusCode);
        Assert.Equal(Token, _factory.Secrets.Values[TrelloConnection.TokenSecret]);
        Assert.True(after!["connected"]!.GetValue<bool>());
        Assert.Equal("operator", after["username"]!.GetValue<string>());
        Assert.DoesNotContain(Token, after.ToJsonString());
        Assert.DoesNotContain(Key, after.ToJsonString());
    }

    [Fact]
    public async Task Callback_UnknownState_IsRejected()
    {
        var response = await _factory.CreateClient().PostAsJsonAsync("/trello/callback/ffffffffffffffffffffffffffffffff", new { token = Token });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Connect_WithoutKey_IsBadRequest()
    {
        _factory.Secrets.Values.Clear();

        var response = await _factory.Authorized().PostAsJsonAsync("/api/trello/connect", new { apiKey = (string?)null });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task TrelloEndpoints_RequireTheBearerToken()
    {
        var response = await _factory.CreateClient().GetAsync("/api/trello/connection");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task BoardsAndLists_ComeFromTrello()
    {
        Connected();
        var client = _factory.Authorized();

        var boards = await client.GetFromJsonAsync<JsonArray>("/api/trello/boards");
        var lists = await client.GetFromJsonAsync<JsonArray>("/api/trello/boards/B1/lists");

        Assert.Equal(["DevCraft", "Home"], boards!.Select(b => b!["name"]!.GetValue<string>()));
        Assert.Equal(["Incoming", "Imported", "Done"], lists!.Select(l => l!["name"]!.GetValue<string>()));
    }

    [Fact]
    public async Task Boards_NotConnected_IsConflict()
    {
        _factory.Secrets.Values.Clear();

        var response = await _factory.Authorized().GetAsync("/api/trello/boards");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Watcher_List_ReportsFailedCards()
    {
        Connected();
        var client = _factory.Authorized();
        var created = await client.PostAsJsonAsync("/api/watchers/trello", NewWatcher(intake: "L1", imported: "L3"));
        var id = (await created.Content.ReadFromJsonAsync<JsonObject>())!["id"]!.GetValue<Guid>();
        _factory.WithDb(db =>
        {
            db.TrelloCardFailures.Add(new DevCraft.Core.Domain.TrelloCardFailure { WatcherId = id, CardId = "c1", Reason = "No label" });
            return db.SaveChanges();
        });

        var listed = await client.GetFromJsonAsync<JsonArray>("/api/watchers/trello");
        await client.DeleteAsync($"/api/watchers/trello/{id}");

        Assert.Equal(1, listed!.Single(w => w!["id"]!.GetValue<Guid>() == id)!["failedCards"]!.GetValue<int>());
    }

    [Fact]
    public async Task Watcher_CreateListRemove_UsesTrelloNames()
    {
        Connected();
        var client = _factory.Authorized();

        var created = await client.PostAsJsonAsync("/api/watchers/trello", NewWatcher(intake: "L1", imported: "L3", interval: 30, autoReady: true));
        var body = (await created.Content.ReadFromJsonAsync<JsonObject>())!;
        var id = body["id"]!.GetValue<Guid>();
        var listed = await client.GetFromJsonAsync<JsonArray>("/api/watchers/trello");
        var removed = await client.DeleteAsync($"/api/watchers/trello/{id}");
        var afterRemove = await client.GetFromJsonAsync<JsonArray>("/api/watchers/trello");

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var watcher = listed!.Single(w => w!["id"]!.GetValue<Guid>() == id)!;
        Assert.Equal("DevCraft", watcher["boardName"]!.GetValue<string>());
        Assert.Equal("Incoming", watcher["intakeListName"]!.GetValue<string>());
        Assert.Equal("Done", watcher["importedListName"]!.GetValue<string>());
        Assert.Equal(30, watcher["intervalSeconds"]!.GetValue<int>());
        Assert.True(watcher["autoReady"]!.GetValue<bool>());
        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
        Assert.DoesNotContain(afterRemove!, w => w!["id"]!.GetValue<Guid>() == id);
    }

    [Theory]
    [InlineData("B1", "L1", "L1", 60, "different")]
    [InlineData("B1", "L1", "L2", 5, "15")]
    [InlineData("B1", "L1", "H1", 60, "list")]
    [InlineData("B9", "L1", "L2", 60, "board")]
    public async Task Watcher_Invalid_IsBadRequest(string board, string intake, string imported, int interval, string message)
    {
        Connected();

        var response = await _factory.Authorized().PostAsJsonAsync("/api/watchers/trello", NewWatcher(board, intake, imported, interval));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains(message, (await response.Content.ReadFromJsonAsync<JsonObject>())!["error"]!.GetValue<string>());
    }

    [Fact]
    public async Task Watcher_SecondOnSameIntakeList_IsRejected()
    {
        Connected();
        var client = _factory.Authorized();
        var first = await client.PostAsJsonAsync("/api/watchers/trello", NewWatcher(intake: "L2", imported: "L3"));
        var firstId = (await first.Content.ReadFromJsonAsync<JsonObject>())!["id"]!.GetValue<Guid>();

        var second = await client.PostAsJsonAsync("/api/watchers/trello", NewWatcher(intake: "L2", imported: "L1"));
        await client.DeleteAsync($"/api/watchers/trello/{firstId}");

        Assert.Equal(HttpStatusCode.BadRequest, second.StatusCode);
    }

    [Fact]
    public async Task Watcher_NoEditEndpoint()
    {
        Connected();

        var response = await _factory.Authorized().PutAsJsonAsync($"/api/watchers/trello/{Guid.NewGuid()}", NewWatcher());

        Assert.Equal(HttpStatusCode.MethodNotAllowed, response.StatusCode);
    }
}
