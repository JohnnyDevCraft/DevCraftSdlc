using System.Security.Cryptography;
using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using DevCraft.Core.Secrets;
using DevCraft.Core.Watchers;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Service.Endpoints;

/// <summary>The Trello connection and watchers (WI-13, WI-16 to WI-18, CL-037).</summary>
public static class TrelloEndpoints
{
    public sealed record ConnectRequest(string? ApiKey);

    public sealed record CallbackRequest(string? Token);

    public sealed record WatcherRequest(string? BoardId, string? IntakeListId, string? ImportedListId, int IntervalSeconds, bool AutoReady);

    public static void Map(WebApplication app)
    {
        var trello = app.MapGroup("/api/trello");

        trello.MapGet("/connection", async (TrelloConnection connection, CancellationToken cancellationToken) =>
            Results.Ok(await connection.StatusAsync(cancellationToken)));

        trello.MapPost("/connect", (ConnectRequest body, TrelloConnection connection, ServiceEnvironment environment) =>
        {
            var result = connection.Start(body.ApiKey, $"http://127.0.0.1:{environment.Config.Api.Port}");
            return result.Ok ? Results.Ok(new { authorizeUrl = result.AuthorizeUrl }) : ApiResults.Bad(result.Error!);
        });

        trello.MapDelete("/connection", (TrelloConnection connection, EventHub events) =>
        {
            connection.Disconnect();
            events.Publish("trello");
            return Results.NoContent();
        });

        trello.MapGet("/boards", (TrelloConnection connection, CancellationToken cancellationToken) =>
            WithApi(connection, async api => Results.Ok(await api.GetBoardsAsync(cancellationToken))));

        trello.MapGet("/boards/{boardId}/lists", (string boardId, TrelloConnection connection, CancellationToken cancellationToken) =>
            WithApi(connection, async api => Results.Ok(await api.GetListsAsync(boardId, cancellationToken))));

        // Trello's authorization page returns here with the token in the URL fragment. Not under /api: the browser
        // that opens it has no bearer token. The one-time state in the path is what makes the POST trusted.
        app.MapGet("/trello/callback/{state}", (string state, HttpContext context) =>
        {
            var nonce = Convert.ToBase64String(RandomNumberGenerator.GetBytes(16));
            context.Response.Headers["Content-Security-Policy"] = $"default-src 'none'; script-src 'nonce-{nonce}'; style-src 'nonce-{nonce}'; connect-src 'self'";
            context.Response.Headers["Referrer-Policy"] = "no-referrer";
            context.Response.Headers["Cache-Control"] = "no-store";
            return Results.Content(CallbackPage(nonce), "text/html; charset=utf-8");
        });

        app.MapPost("/trello/callback/{state}", async (string state, CallbackRequest body, TrelloConnection connection, EventHub events, CancellationToken cancellationToken) =>
        {
            var result = await connection.CompleteAsync(state, body.Token, cancellationToken);
            if (!result.Ok)
            {
                return ApiResults.Bad(result.Error!);
            }

            events.Publish("trello");
            return Results.Ok(new { ok = true });
        });

        var watchers = app.MapGroup("/api/watchers/trello");

        watchers.MapGet("", async (IDbContextFactory<DevCraftDbContext> factory, TrelloWatcherMonitor monitor) =>
        {
            await using var db = await factory.CreateDbContextAsync();
            var list = await db.TrelloWatchers.AsNoTracking().OrderBy(w => w.DateCreated).ToListAsync();
            var failed = await FailedCards(db);
            return Results.Ok(list.Select(w => View(w, monitor.StatusOf(w.Id), failed.GetValueOrDefault(w.Id))));
        });

        watchers.MapPost("", async (WatcherRequest body, IDbContextFactory<DevCraftDbContext> factory, TrelloConnection connection, TrelloWatcherMonitor monitor, EventHub events, CancellationToken cancellationToken) =>
        {
            if (body.IntervalSeconds < TrelloWatcher.MinimumIntervalSeconds || body.IntervalSeconds > 86_400)
            {
                return ApiResults.Bad($"The interval must be between {TrelloWatcher.MinimumIntervalSeconds} and 86400 seconds.");
            }

            if (string.IsNullOrWhiteSpace(body.BoardId) || string.IsNullOrWhiteSpace(body.IntakeListId) || string.IsNullOrWhiteSpace(body.ImportedListId))
            {
                return ApiResults.Bad("Choose a board, an intake list and an imported list.");
            }

            if (body.IntakeListId == body.ImportedListId)
            {
                return ApiResults.Bad("The imported list must be different from the intake list.");
            }

            ITrelloApi? api;
            try
            {
                api = connection.Api();
            }
            catch (SecretStoreException exception)
            {
                return Results.Conflict(new { ok = false, error = exception.Message });
            }

            if (api is null)
            {
                return Results.Conflict(new { ok = false, error = "Connect to Trello first." });
            }

            TrelloBoard? board;
            IReadOnlyList<TrelloList> lists;
            try
            {
                board = (await api.GetBoardsAsync(cancellationToken)).FirstOrDefault(b => b.Id == body.BoardId);
                if (board is null)
                {
                    return ApiResults.Bad("That board is not one of your open Trello boards.");
                }

                lists = await api.GetListsAsync(board.Id, cancellationToken);
            }
            catch (HttpRequestException exception)
            {
                return Results.Conflict(new { ok = false, error = $"Trello: {exception.Message}" });
            }

            var intake = lists.FirstOrDefault(l => l.Id == body.IntakeListId);
            var imported = lists.FirstOrDefault(l => l.Id == body.ImportedListId);
            if (intake is null || imported is null)
            {
                return ApiResults.Bad($"Both lists must be open lists on the board '{board.Name}'.");
            }

            await using var db = await factory.CreateDbContextAsync(cancellationToken);
            if (await db.TrelloWatchers.AnyAsync(w => w.IntakeListId == intake.Id, cancellationToken))
            {
                return ApiResults.Bad($"A watcher already watches the list '{intake.Name}'.");
            }

            var watcher = new TrelloWatcher
            {
                BoardId = board.Id,
                BoardName = board.Name,
                IntakeListId = intake.Id,
                IntakeListName = intake.Name,
                ImportedListId = imported.Id,
                ImportedListName = imported.Name,
                IntervalSeconds = body.IntervalSeconds,
                AutoReady = body.AutoReady,
            };
            db.TrelloWatchers.Add(watcher);
            await db.SaveChangesAsync(cancellationToken);
            events.Publish("watcher", watcher.Id);
            return Results.Created($"/api/watchers/trello/{watcher.Id}", View(watcher, null, 0));
        });

        watchers.MapDelete("/{id:guid}", async (Guid id, IDbContextFactory<DevCraftDbContext> factory, TrelloWatcherMonitor monitor, EventHub events) =>
        {
            await using var db = await factory.CreateDbContextAsync();
            var watcher = await db.TrelloWatchers.FirstOrDefaultAsync(w => w.Id == id);
            if (watcher is null)
            {
                return ApiResults.NotFound("Watcher");
            }

            db.TrelloWatchers.Remove(watcher);
            db.TrelloCardFailures.RemoveRange(db.TrelloCardFailures.Where(f => f.WatcherId == id));
            await db.SaveChangesAsync();
            monitor.Forget(id);
            events.Publish("watcher", id);
            return Results.NoContent();
        });

        watchers.MapPost("/poll", async (IDbContextFactory<DevCraftDbContext> factory, TrelloWatcherMonitor monitor) =>
        {
            await monitor.PollAsync(force: true, CancellationToken.None);
            await using var db = await factory.CreateDbContextAsync();
            var list = await db.TrelloWatchers.AsNoTracking().OrderBy(w => w.DateCreated).ToListAsync();
            var failed = await FailedCards(db);
            return Results.Ok(list.Select(w => View(w, monitor.StatusOf(w.Id), failed.GetValueOrDefault(w.Id))));
        });
    }

    private static async Task<IResult> WithApi(TrelloConnection connection, Func<ITrelloApi, Task<IResult>> action)
    {
        try
        {
            var api = connection.Api();
            return api is null ? Results.Conflict(new { ok = false, error = "Connect to Trello first." }) : await action(api);
        }
        catch (SecretStoreException exception)
        {
            return Results.Conflict(new { ok = false, error = exception.Message });
        }
        catch (HttpRequestException exception)
        {
            return Results.Conflict(new { ok = false, error = $"Trello: {exception.Message}" });
        }
    }

    /// <summary>Cards per watcher waiting for a label that names a Project (CL-008).</summary>
    private static Task<Dictionary<Guid, int>> FailedCards(DevCraftDbContext db) =>
        db.TrelloCardFailures.GroupBy(f => f.WatcherId).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Count);

    private static object View(TrelloWatcher w, WatcherStatus? status, int failedCards) => new
    {
        w.Id,
        w.BoardId,
        w.BoardName,
        w.IntakeListId,
        w.IntakeListName,
        w.ImportedListId,
        w.ImportedListName,
        w.IntervalSeconds,
        w.AutoReady,
        w.DateCreated,
        lastRun = status?.LastRun,
        lastImported = status?.LastImported ?? 0,
        totalImported = status?.TotalImported ?? 0,
        lastError = status?.LastError,
        failedCards,
    };

    private static string CallbackPage(string nonce) => $$"""
        <!doctype html>
        <html lang="en">
        <head>
        <meta charset="utf-8">
        <meta name="viewport" content="width=device-width, initial-scale=1">
        <title>DevCraft · Trello</title>
        <style nonce="{{nonce}}">
          body { font: 16px/1.5 system-ui, sans-serif; background: #0f1115; color: #e6e8eb; display: grid; place-items: center; min-height: 100vh; margin: 0; }
          main { max-width: 32rem; padding: 2rem; text-align: center; }
          .ok { color: #5ad19a; } .bad { color: #ff7a7a; }
        </style>
        </head>
        <body>
        <main>
          <h1>DevCraft</h1>
          <p id="message">Connecting to Trello…</p>
        </main>
        <script nonce="{{nonce}}">
          (async () => {
            const message = document.getElementById('message');
            const params = new URLSearchParams(location.hash.slice(1));
            const token = params.get('token');
            history.replaceState(null, '', location.pathname);
            if (!token) {
              message.className = 'bad';
              message.textContent = 'Trello did not return a token. Close this window and try again from DevCraft.';
              return;
            }
            try {
              const response = await fetch(location.pathname, {
                method: 'POST',
                headers: { 'Content-Type': 'application/json' },
                body: JSON.stringify({ token }),
              });
              const body = await response.json().catch(() => ({}));
              if (response.ok) {
                message.className = 'ok';
                message.textContent = 'DevCraft is connected to Trello. You can close this window and return to DevCraft.';
              } else {
                message.className = 'bad';
                message.textContent = body.error || 'DevCraft could not connect to Trello.';
              }
            } catch {
              message.className = 'bad';
              message.textContent = 'The DevCraft service did not answer. Is it running?';
            }
          })();
        </script>
        </body>
        </html>
        """;
}
