using DevCraft.Core.Data;
using DevCraft.Core.Workflow;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Core.FeatureReads;

/// <summary>
/// The bounded, lossless Feature reads (WI-8 R1.1): log index, summary, exact entry and chunk reads, bootstrap,
/// resources and the current-cycle handoff. Every query is scoped to the Feature, projects only the columns it needs and
/// applies order and limits in SQL; nothing here loads the full log or writes to the database.
/// </summary>
public sealed partial class FeatureReadService(IDbContextFactory<DevCraftDbContext> factory, string token, LogCursor cursors)
{
    public const string InvalidCursor = "invalid_cursor";
    public const string CursorExpired = "cursor_expired";

    private const string FeatureNotFound = "Feature not found.";

    public async Task<ReadResult<LogIndexPage>> ListLogsAsync(Guid featureId, LogIndexRequest request, CancellationToken cancellationToken = default)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        if (!await db.Features.AnyAsync(f => f.Id == featureId, cancellationToken))
        {
            return ReadResult<LogIndexPage>.NotFound(FeatureNotFound);
        }

        CursorPosition? position = null;
        if (request.Cursor is { } token)
        {
            var check = cursors.Read(token, featureId, request.FilterHash(), out var read);
            switch (check)
            {
                case CursorCheck.Expired:
                    return ReadResult<LogIndexPage>.Invalid("The cursor was issued before the service restarted. Start again from the first page, or continue with before=<the last logId you read>.", CursorExpired);
                case CursorCheck.Invalid:
                    return ReadResult<LogIndexPage>.Invalid("The cursor is not valid for this Feature, filter and order. Use the nextCursor of the previous page with the same query.", InvalidCursor);
            }

            position = read;
        }

        var after = await EntryPosition(db, featureId, request.After, cancellationToken);
        var before = await EntryPosition(db, featureId, request.Before, cancellationToken);
        if (after is null && request.After?.LogId is not null || before is null && request.Before?.LogId is not null)
        {
            return ReadResult<LogIndexPage>.Invalid("after and before must name a log entry of this Feature.");
        }

        var rows = await LogIndexQuery.Page(db.FeatureLogs.AsNoTracking(), featureId, request, position, request.Limit + 1, after, before)
            .Select(LogIndexQuery.Row)
            .ToListAsync(cancellationToken);
        return ReadResult<LogIndexPage>.Ok(FillPage(rows, request.Limit, row => cursors.Issue(featureId, request.FilterHash(), row.LogDate, row.Id), featureId));
    }

    public async Task<ReadResult<FeatureLogSummary>> SummaryAsync(Guid featureId, CancellationToken cancellationToken = default)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        if (!await db.Features.AnyAsync(f => f.Id == featureId, cancellationToken))
        {
            return ReadResult<FeatureLogSummary>.NotFound(FeatureNotFound);
        }

        return ReadResult<FeatureLogSummary>.Ok(await Summary(db, featureId, cancellationToken));
    }

    private static async Task<FeatureLogSummary> Summary(DevCraftDbContext db, Guid featureId, CancellationToken cancellationToken)
    {
        var count = await db.FeatureLogs.CountAsync(l => l.FeatureId == featureId, cancellationToken);
        var newest = await LogIndexQuery.Ordered(db.FeatureLogs.AsNoTracking().Where(l => l.FeatureId == featureId), descending: true)
            .Select(l => new { l.Id, l.LogDate })
            .FirstOrDefaultAsync(cancellationToken);
        return new FeatureLogSummary(count, newest?.Id, newest?.LogDate);
    }

    /// <summary>The <c>(LogDate, Id)</c> of a bound given as a log ID of this Feature; null when it names none.</summary>
    private static async Task<CursorPosition?> EntryPosition(DevCraftDbContext db, Guid featureId, LogBound? bound, CancellationToken cancellationToken)
    {
        if (bound?.LogId is not { } id)
        {
            return null;
        }

        var row = await db.FeatureLogs.AsNoTracking().Where(l => l.Id == id && l.FeatureId == featureId)
            .Select(l => new { l.LogDate, l.Id }).FirstOrDefaultAsync(cancellationToken);
        return row is null ? null : new CursorPosition(row.LogDate, row.Id);
    }

    /// <summary>
    /// Adds rows in order while the page stays within the budget (WI-8 D5). <paramref name="rows"/> holds up to
    /// <paramref name="limit"/> + 1 rows; the extra one only shows that more exist.
    /// </summary>
    private LogIndexPage FillPage(List<LogRow> rows, int limit, Func<LogRow, string> cursorFor, Guid featureId)
    {
        var items = new List<LogIndexItem>();
        var included = new List<LogRow>();
        foreach (var row in rows.Take(limit))
        {
            items.Add(Item(featureId, row));
            if (!ResponseBudget.Fits(ServiceJson.Serialize(new LogIndexPage(items, true, cursorFor(row), BudgetInfo.Current))) && items.Count > 1)
            {
                items.RemoveAt(items.Count - 1);
                break;
            }

            included.Add(row);
        }

        var hasMore = included.Count < rows.Count;
        return new LogIndexPage(items, hasMore, hasMore ? cursorFor(included[^1]) : null, BudgetInfo.Current);
    }

    private LogIndexItem Item(Guid featureId, LogRow row)
    {
        var served = Served(row);
        return new LogIndexItem(row.Id, row.LogDate, row.Type, row.Status, AuthorName(row), row.AgentId, row.ReviewAgentId,
            row.AgentProcessId, row.Origin, served.Length, LogPreview.Of(served), IsRemote(row.Origin), FeatureReadRoutes.LogEntry(featureId, row.Id));
    }

    private string Served(LogRow row) => ServedText.For(row.Content, row.Origin, token);

    private static bool IsRemote(string? origin) => origin == LogAuthor.ManagerOrigin;

    /// <summary>The author name exactly as the legacy log view shows it.</summary>
    private static string AuthorName(LogRow row) =>
        IsRemote(row.Origin) ? LogAuthor.Manager.DisplayName : row.AgentName ?? row.ReviewAgentName ?? "Operator";
}
