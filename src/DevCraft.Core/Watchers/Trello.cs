using System.Collections.Concurrent;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using DevCraft.Core.Secrets;
using DevCraft.Core.Workflow;

namespace DevCraft.Core.Watchers;

public sealed record TrelloMember(string Id, string Username, string FullName);

public sealed record TrelloBoard(string Id, string Name);

public sealed record TrelloList(string Id, string Name);

/// <summary>A Trello card. <see cref="Labels"/> are the label names, which pick the Work Item's Projects (CL-003).</summary>
public sealed record TrelloCard(string Id, string ShortLink, string Name, string? Desc, string ShortUrl, IReadOnlyList<string>? Labels = null);

public interface ITrelloApi
{
    Task<TrelloMember> GetMemberAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<TrelloBoard>> GetBoardsAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<TrelloList>> GetListsAsync(string boardId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<TrelloCard>> GetCardsAsync(string listId, CancellationToken cancellationToken = default);

    Task MoveCardAsync(string cardId, string listId, CancellationToken cancellationToken = default);

    /// <summary>Adds a comment to a card (CL-008).</summary>
    Task CommentAsync(string cardId, string text, CancellationToken cancellationToken = default);
}

public interface ITrelloApiFactory
{
    ITrelloApi Create(string key, string token);
}

/// <summary>One poll: cards imported and moved, the error if any, and cards waiting for a Project label (CL-008).</summary>
public sealed record TrelloPollResult(int Imported, int Moved, string? Error, int Failed = 0);

/// <summary>
/// Imports new cards from a watcher's intake list as Work Items (Name, Description, External ID, External URL; system
/// Trello; automation Full) and moves each card to the imported list (WI-13, WI-14). A card already imported is only
/// moved, so a failed move never creates a duplicate. A missing board or list imports nothing (WI-18).
/// Each card label that names a Project (ignoring case and surrounding spaces) links that Project as Writes; other
/// labels are ignored. A card with no such label stays in the intake list and gets one comment (CL-003, CL-008).
/// </summary>
public sealed class TrelloCardImporter(DevCraftDbContext db, IClock clock)
{
    public async Task<TrelloPollResult> PollAsync(TrelloWatcher watcher, ITrelloApi api, CancellationToken cancellationToken = default)
    {
        int imported = 0, moved = 0, failed = 0;
        try
        {
            var lists = await api.GetListsAsync(watcher.BoardId, cancellationToken);
            if (!lists.Any(l => l.Id == watcher.IntakeListId) || !lists.Any(l => l.Id == watcher.ImportedListId))
            {
                var missing = lists.Any(l => l.Id == watcher.IntakeListId) ? watcher.ImportedListName : watcher.IntakeListName;
                return new TrelloPollResult(0, 0, $"The list '{missing}' is no longer on the board '{watcher.BoardName}'. Remove this watcher and add a new one.");
            }

            var workflow = new WorkItemWorkflow(db, clock);
            var projects = db.Projects.Select(p => new { p.Id, p.Name }).ToList();
            foreach (var card in await api.GetCardsAsync(watcher.IntakeListId, cancellationToken))
            {
                var exists = db.WorkItems.Any(w => w.System == WorkItemSystem.Trello
                                                   && (w.ExternalId == card.ShortLink || w.ExternalId == card.Id || w.ExternalUrl == card.ShortUrl));
                if (!exists)
                {
                    var labels = (card.Labels ?? []).Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
                    var matched = projects.Where(p => labels.Any(l => string.Equals(l, p.Name.Trim(), StringComparison.OrdinalIgnoreCase))).ToList();
                    if (matched.Count == 0)
                    {
                        await RecordFailureAsync(watcher, card, api, cancellationToken);
                        failed++;
                        continue;
                    }

                    var item = workflow.Create(new WorkItem
                    {
                        Name = string.IsNullOrWhiteSpace(card.Name) ? card.ShortLink : card.Name.Trim(),
                        Description = string.IsNullOrWhiteSpace(card.Desc) ? null : card.Desc,
                        System = WorkItemSystem.Trello,
                        ExternalId = card.ShortLink,
                        ExternalUrl = card.ShortUrl,
                        AutomationLevel = AutomationLevel.Full,
                    });
                    foreach (var project in matched)
                    {
                        db.WorkItemProjects.Add(new WorkItemProject { WorkItemId = item.Id, ProjectId = project.Id, Writes = true });
                    }

                    db.TrelloCardFailures.RemoveRange(db.TrelloCardFailures.Where(f => f.WatcherId == watcher.Id && f.CardId == card.Id));
                    db.SaveChanges();
                    if (watcher.AutoReady)
                    {
                        workflow.MarkReady(item.Id);
                    }

                    imported++;
                }

                await api.MoveCardAsync(card.Id, watcher.ImportedListId, cancellationToken);
                moved++;
            }

            return new TrelloPollResult(imported, moved, null, failed);
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or TaskCanceledException)
        {
            return new TrelloPollResult(imported, moved, exception.Message, failed);
        }
    }

    public const string NoProjectLabel = "DevCraft: no label matches a Project. Add a label named after a Project.";

    /// <summary>Comments on a card the first time it fails, and remembers it so later polls stay quiet (CL-008).</summary>
    private async Task RecordFailureAsync(TrelloWatcher watcher, TrelloCard card, ITrelloApi api, CancellationToken cancellationToken)
    {
        if (db.TrelloCardFailures.Any(f => f.WatcherId == watcher.Id && f.CardId == card.Id))
        {
            return;
        }

        await api.CommentAsync(card.Id, NoProjectLabel, cancellationToken);
        db.TrelloCardFailures.Add(new TrelloCardFailure { WatcherId = watcher.Id, CardId = card.Id, Reason = "No label matches a Project.", CommentedAt = clock.UtcNow });
        db.SaveChanges();
    }
}

/// <summary>The Trello REST API with the operator's key and token.</summary>
public sealed class TrelloHttpApi(HttpClient http, string key, string token) : ITrelloApi
{
    private const string Root = "https://api.trello.com/1";

    public async Task<TrelloMember> GetMemberAsync(CancellationToken cancellationToken = default)
    {
        var member = await http.GetFromJsonAsync<MemberDto>($"{Root}/members/me?fields=id,username,fullName&{Auth()}", cancellationToken);
        return member is null ? throw new HttpRequestException("Trello returned no member.") : new TrelloMember(member.Id, member.Username, member.FullName ?? "");
    }

    public async Task<IReadOnlyList<TrelloBoard>> GetBoardsAsync(CancellationToken cancellationToken = default)
    {
        var boards = await http.GetFromJsonAsync<List<NamedDto>>($"{Root}/members/me/boards?filter=open&fields=id,name&{Auth()}", cancellationToken);
        return (boards ?? []).Select(b => new TrelloBoard(b.Id, b.Name)).OrderBy(b => b.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public async Task<IReadOnlyList<TrelloList>> GetListsAsync(string boardId, CancellationToken cancellationToken = default)
    {
        var lists = await http.GetFromJsonAsync<List<NamedDto>>($"{Root}/boards/{Uri.EscapeDataString(boardId)}/lists?filter=open&fields=id,name&{Auth()}", cancellationToken);
        return (lists ?? []).Select(l => new TrelloList(l.Id, l.Name)).ToList();
    }

    public async Task<IReadOnlyList<TrelloCard>> GetCardsAsync(string listId, CancellationToken cancellationToken = default)
    {
        var cards = await http.GetFromJsonAsync<List<CardDto>>($"{Root}/lists/{Uri.EscapeDataString(listId)}/cards?fields=id,shortLink,name,desc,shortUrl,labels&{Auth()}", cancellationToken);
        return (cards ?? []).Select(c => new TrelloCard(c.Id, c.ShortLink, c.Name, c.Desc, c.ShortUrl, (c.Labels ?? []).Select(l => l.Name ?? "").ToList())).ToList();
    }

    public async Task CommentAsync(string cardId, string text, CancellationToken cancellationToken = default)
    {
        using var response = await http.PostAsync($"{Root}/cards/{Uri.EscapeDataString(cardId)}/actions/comments?text={Uri.EscapeDataString(text)}&{Auth()}", null, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task MoveCardAsync(string cardId, string listId, CancellationToken cancellationToken = default)
    {
        using var response = await http.PutAsync($"{Root}/cards/{Uri.EscapeDataString(cardId)}?idList={Uri.EscapeDataString(listId)}&{Auth()}", null, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    private string Auth() => $"key={Uri.EscapeDataString(key)}&token={Uri.EscapeDataString(token)}";

    private sealed record MemberDto(
        [property: JsonPropertyName("id")] string Id,
        [property: JsonPropertyName("username")] string Username,
        [property: JsonPropertyName("fullName")] string? FullName);

    private sealed record NamedDto([property: JsonPropertyName("id")] string Id, [property: JsonPropertyName("name")] string Name);

    private sealed record CardDto(
        [property: JsonPropertyName("id")] string Id,
        [property: JsonPropertyName("shortLink")] string ShortLink,
        [property: JsonPropertyName("name")] string Name,
        [property: JsonPropertyName("desc")] string? Desc,
        [property: JsonPropertyName("shortUrl")] string ShortUrl,
        [property: JsonPropertyName("labels")] List<LabelDto>? Labels = null);

    private sealed record LabelDto([property: JsonPropertyName("name")] string? Name);
}

public sealed class TrelloHttpApiFactory(Func<HttpClient> client) : ITrelloApiFactory
{
    public ITrelloApi Create(string key, string token) => new TrelloHttpApi(client(), key, token);
}

public sealed record TrelloConnectionStatus(bool HasApiKey, bool Connected, string? Username, string? Error);

public sealed record TrelloConnectStart(bool Ok, string? Error, string? AuthorizeUrl);

/// <summary>
/// The operator's Trello connection (WI-16): the API key they enter once, and the token Trello's authorization page
/// returns to the service's callback page. Both are kept in the OS keychain and never returned to the UI. Each
/// authorization carries a one-time state value that expires after <see cref="StateLifetime"/>.
/// </summary>
public sealed partial class TrelloConnection(ISecretStore secrets, ITrelloApiFactory apis, IClock clock)
{
    public const string ApiKeySecret = "trello.api-key";
    public const string TokenSecret = "trello.token";
    public static readonly TimeSpan StateLifetime = TimeSpan.FromMinutes(10);

    private readonly ConcurrentDictionary<string, DateTime> _states = new(StringComparer.Ordinal);

    public TrelloConnectStart Start(string? apiKey, string callbackBase)
    {
        try
        {
            var key = apiKey?.Trim();
            if (!string.IsNullOrEmpty(key))
            {
                if (!KeyPattern().IsMatch(key))
                {
                    return new TrelloConnectStart(false, "That doesn't look like a Trello API key: it should be 32 letters and digits.", null);
                }

                secrets.Set(ApiKeySecret, key);
            }
            else
            {
                key = secrets.Get(ApiKeySecret);
                if (string.IsNullOrEmpty(key))
                {
                    return new TrelloConnectStart(false, "Enter your Trello API key first.", null);
                }
            }

            var now = clock.UtcNow;
            foreach (var expired in _states.Where(s => s.Value <= now).Select(s => s.Key).ToList())
            {
                _states.TryRemove(expired, out _);
            }

            var state = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
            _states[state] = now + StateLifetime;
            var returnUrl = $"{callbackBase.TrimEnd('/')}/trello/callback/{state}";
            var url = "https://trello.com/1/authorize?expiration=never&name=DevCraft&scope=read%2Cwrite&response_type=token"
                      + $"&callback_method=fragment&key={Uri.EscapeDataString(key)}&return_url={Uri.EscapeDataString(returnUrl)}";
            return new TrelloConnectStart(true, null, url);
        }
        catch (SecretStoreException exception)
        {
            return new TrelloConnectStart(false, exception.Message, null);
        }
    }

    public async Task<WorkflowResult> CompleteAsync(string state, string? token, CancellationToken cancellationToken = default)
    {
        if (!_states.TryRemove(state ?? "", out var expires))
        {
            return new WorkflowResult(false, "This authorization link is not valid. Start again from DevCraft.");
        }

        if (clock.UtcNow >= expires)
        {
            return new WorkflowResult(false, "This authorization link has expired. Start again from DevCraft.");
        }

        token = token?.Trim();
        if (string.IsNullOrEmpty(token) || !TokenPattern().IsMatch(token))
        {
            return new WorkflowResult(false, "Trello did not return a token.");
        }

        try
        {
            var key = secrets.Get(ApiKeySecret);
            if (string.IsNullOrEmpty(key))
            {
                return new WorkflowResult(false, "The Trello API key is missing. Start again from DevCraft.");
            }

            await apis.Create(key, token).GetMemberAsync(cancellationToken);
            secrets.Set(TokenSecret, token);
            return new WorkflowResult(true);
        }
        catch (HttpRequestException exception)
        {
            return new WorkflowResult(false, $"Trello rejected the token: {exception.Message}");
        }
        catch (SecretStoreException exception)
        {
            return new WorkflowResult(false, exception.Message);
        }
    }

    public async Task<TrelloConnectionStatus> StatusAsync(CancellationToken cancellationToken = default)
    {
        string? key, token;
        try
        {
            key = secrets.Get(ApiKeySecret);
            token = secrets.Get(TokenSecret);
        }
        catch (SecretStoreException exception)
        {
            return new TrelloConnectionStatus(false, false, null, exception.Message);
        }

        var hasKey = !string.IsNullOrEmpty(key);
        if (!hasKey || string.IsNullOrEmpty(token))
        {
            return new TrelloConnectionStatus(hasKey, false, null, null);
        }

        try
        {
            var member = await apis.Create(key!, token).GetMemberAsync(cancellationToken);
            return new TrelloConnectionStatus(true, true, member.Username, null);
        }
        catch (HttpRequestException exception)
        {
            return new TrelloConnectionStatus(true, false, null, $"Trello rejected the saved token: {exception.Message}");
        }
    }

    /// <summary>The API with the saved key and token, or null when DevCraft is not connected.</summary>
    public ITrelloApi? Api()
    {
        var key = secrets.Get(ApiKeySecret);
        var token = secrets.Get(TokenSecret);
        return string.IsNullOrEmpty(key) || string.IsNullOrEmpty(token) ? null : apis.Create(key, token);
    }

    public void Disconnect() => secrets.Delete(TokenSecret);

    [GeneratedRegex("^[A-Za-z0-9]{32}$")]
    private static partial Regex KeyPattern();

    [GeneratedRegex("^[A-Za-z0-9]{32,512}$")]
    private static partial Regex TokenPattern();
}
