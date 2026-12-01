using System.Net.Http.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using DevCraft.Core.Automation;
using DevCraft.Core.Configuration;
using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using DevCraft.Core.Workflow;

namespace DevCraft.Core.Watchers;

public sealed record TrelloList(string Id, string Name);

public sealed record TrelloCard(string Id, string ShortLink, string Name, string? Desc, string ShortUrl);

public interface ITrelloApi
{
    Task<IReadOnlyList<TrelloList>> GetListsAsync(string board, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<TrelloCard>> GetCardsAsync(string listId, CancellationToken cancellationToken = default);

    Task MoveCardAsync(string cardId, string listId, CancellationToken cancellationToken = default);
}

public sealed record TrelloPollResult(int Imported, int Moved, string? Error);

/// <summary>
/// Imports new cards from a watched Trello list as Work Items (Name, Description, External ID, External URL; system
/// Trello; automation Full) and moves each card to the target list (WI-13, WI-14). A card already imported is only
/// moved, so a failed move never creates a duplicate.
/// </summary>
public sealed class TrelloWatcher(DevCraftDbContext db, IClock clock)
{
    public async Task<TrelloPollResult> PollAsync(TrelloWatcherSettings settings, ITrelloApi api, CancellationToken cancellationToken = default)
    {
        int imported = 0, moved = 0;
        try
        {
            var lists = await api.GetListsAsync(settings.Board, cancellationToken);
            var source = Find(lists, settings.SourceList);
            var target = Find(lists, settings.TargetList);
            if (source is null || target is null)
            {
                var missing = source is null ? settings.SourceList : settings.TargetList;
                return new TrelloPollResult(0, 0, $"List '{missing}' was not found on board {settings.Board}.");
            }

            var workflow = new WorkItemWorkflow(db, clock);
            foreach (var card in await api.GetCardsAsync(source.Id, cancellationToken))
            {
                var exists = db.WorkItems.Any(w => w.System == WorkItemSystem.Trello
                                                   && (w.ExternalId == card.ShortLink || w.ExternalId == card.Id || w.ExternalUrl == card.ShortUrl));
                if (!exists)
                {
                    var item = workflow.Create(new WorkItem
                    {
                        Name = string.IsNullOrWhiteSpace(card.Name) ? card.ShortLink : card.Name.Trim(),
                        Description = string.IsNullOrWhiteSpace(card.Desc) ? null : card.Desc,
                        System = WorkItemSystem.Trello,
                        ExternalId = card.ShortLink,
                        ExternalUrl = card.ShortUrl,
                        AutomationLevel = AutomationLevel.Full,
                    });
                    if (settings.AutoReady)
                    {
                        workflow.MarkReady(item.Id);
                    }

                    imported++;
                }

                await api.MoveCardAsync(card.Id, target.Id, cancellationToken);
                moved++;
            }

            return new TrelloPollResult(imported, moved, null);
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or TaskCanceledException)
        {
            return new TrelloPollResult(imported, moved, exception.Message);
        }
    }

    private static TrelloList? Find(IReadOnlyList<TrelloList> lists, string nameOrId) =>
        lists.FirstOrDefault(l => l.Id == nameOrId)
        ?? lists.FirstOrDefault(l => string.Equals(l.Name.Trim(), nameOrId.Trim(), StringComparison.OrdinalIgnoreCase));
}

/// <summary>The Trello REST API with the operator's key and token.</summary>
public sealed partial class TrelloHttpApi(HttpClient http, string key, string token) : ITrelloApi
{
    private const string Root = "https://api.trello.com/1";

    /// <summary>The board ID or short link from a board URL, short link or ID.</summary>
    public static string BoardKey(string board)
    {
        var match = BoardUrl().Match(board);
        return match.Success ? match.Groups[1].Value : board.Trim();
    }

    public async Task<IReadOnlyList<TrelloList>> GetListsAsync(string board, CancellationToken cancellationToken = default)
    {
        var lists = await http.GetFromJsonAsync<List<ListDto>>($"{Root}/boards/{Uri.EscapeDataString(BoardKey(board))}/lists?fields=id,name&{Auth()}", cancellationToken);
        return (lists ?? []).Select(l => new TrelloList(l.Id, l.Name)).ToList();
    }

    public async Task<IReadOnlyList<TrelloCard>> GetCardsAsync(string listId, CancellationToken cancellationToken = default)
    {
        var cards = await http.GetFromJsonAsync<List<CardDto>>($"{Root}/lists/{Uri.EscapeDataString(listId)}/cards?fields=id,shortLink,name,desc,shortUrl&{Auth()}", cancellationToken);
        return (cards ?? []).Select(c => new TrelloCard(c.Id, c.ShortLink, c.Name, c.Desc, c.ShortUrl)).ToList();
    }

    public async Task MoveCardAsync(string cardId, string listId, CancellationToken cancellationToken = default)
    {
        using var response = await http.PutAsync($"{Root}/cards/{Uri.EscapeDataString(cardId)}?idList={Uri.EscapeDataString(listId)}&{Auth()}", null, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    private string Auth() => $"key={Uri.EscapeDataString(key)}&token={Uri.EscapeDataString(token)}";

    [GeneratedRegex(@"trello\.com/b/([A-Za-z0-9]+)")]
    private static partial Regex BoardUrl();

    private sealed record ListDto([property: JsonPropertyName("id")] string Id, [property: JsonPropertyName("name")] string Name);

    private sealed record CardDto(
        [property: JsonPropertyName("id")] string Id,
        [property: JsonPropertyName("shortLink")] string ShortLink,
        [property: JsonPropertyName("name")] string Name,
        [property: JsonPropertyName("desc")] string? Desc,
        [property: JsonPropertyName("shortUrl")] string ShortUrl);
}

/// <summary>
/// Reads the Trello key and token from the environment: the service's own first, else the operator's login shell, which
/// a launchd or systemd service does not inherit (WI-16). Nothing is stored.
/// </summary>
public static class TrelloCredentials
{
    public static async Task<(string? Key, string? Token)> ResolveAsync(TrelloWatcherSettings settings, IShellRunner shell, string workingDirectory, CancellationToken cancellationToken = default)
    {
        return (await ReadAsync(settings.ApiKeyVariable, shell, workingDirectory, cancellationToken),
            await ReadAsync(settings.TokenVariable, shell, workingDirectory, cancellationToken));
    }

    private static async Task<string?> ReadAsync(string name, IShellRunner shell, string workingDirectory, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(name) || !Regex.IsMatch(name, "^[A-Za-z_][A-Za-z0-9_]*$"))
        {
            return null;
        }

        if (Environment.GetEnvironmentVariable(name) is { Length: > 0 } value)
        {
            return value;
        }

        var command = OperatingSystem.IsWindows() ? $"[Environment]::GetEnvironmentVariable('{name}')" : $"printenv {name}";
        var result = await shell.RunAsync(command, workingDirectory, cancellationToken);
        var output = result.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).LastOrDefault();
        return result.ExitCode == 0 && !string.IsNullOrWhiteSpace(output) ? output : null;
    }
}
