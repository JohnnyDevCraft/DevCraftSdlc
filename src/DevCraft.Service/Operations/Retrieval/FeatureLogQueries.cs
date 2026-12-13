using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using DevCraft.Core.Retrieval;
using DevCraft.Core.Workflow;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Service.Operations.Retrieval;

/// <summary>
/// The Feature log index and single-entry reads (WI-132 R2.1-R2.5, R2.10). The index reads metadata and a short SQL
/// substring for the preview, never a full body; a single read loads only that entry.
/// </summary>
public static class FeatureLogQueries
{
    /// <summary>The characters read from SQL for a preview, before it is neutralized and cut to 200.</summary>
    private const int PreviewSource = 400;
    private const int ShrunkPreviewChars = 40;

    public sealed record IndexFilter(
        string? Order, int? Iteration, string? Type, string? Status, string? Author, string? Contains,
        DateTime? From, DateTime? To, string? Resolution, int? Limit, string? Cursor);

    private sealed record Row(
        Guid Id, long Sequence, DateTime? LogDate, LogType Type, FeatureStatus Status, int? Iteration, string? Origin,
        int ContentLength, string? Head, Guid? AgentId, Guid? ReviewAgentId, DateTime? ResolvedAt, string? ResolvedBy);

    public static string AuthorOf(string? origin, string? agentName, string? reviewAgentName) =>
        LogAuthor.NameOf(origin, agentName, reviewAgentName);

    public static async Task<IResult> IndexAsync(DevCraftDbContext db, RetrievalUrls urls, IndexFilter filter, Func<string, string> nextUrl, CancellationToken cancellationToken)
    {
        var featureId = urls.FeatureId;
        var descending = !string.Equals(filter.Order, "asc", StringComparison.OrdinalIgnoreCase);
        if (filter.Order is not null && descending && !string.Equals(filter.Order, "desc", StringComparison.OrdinalIgnoreCase))
        {
            return RetrievalResults.Bad("order must be asc or desc.");
        }

        var limit = Math.Clamp(filter.Limit ?? ResponseBudget.MaxPageItems, 1, ResponseBudget.MaxPageItems);
        var owner = featureId.ToString("N") + (descending ? "d" : "a");
        long top;
        long? position = null;
        if (filter.Cursor is not null)
        {
            var cursor = RetrievalCursor.Decode(filter.Cursor);
            if (cursor is null || !long.TryParse(cursor.Snapshot, out top))
            {
                return RetrievalResults.Bad("The cursor is not valid. Start again from the first page of the log index.");
            }

            if (cursor.Owner != owner)
            {
                return RetrievalResults.Stale("The cursor belongs to another log index or order. Start again from the first page.", urls.LogIndex);
            }

            position = cursor.Position;
        }
        else
        {
            top = await db.FeatureLogs.Where(l => l.FeatureId == featureId).MaxAsync(l => (long?)l.Sequence, cancellationToken) ?? 0;
        }

        var query = db.FeatureLogs.AsNoTracking().Where(l => l.FeatureId == featureId && l.Sequence <= top);
        var filtered = Filter(query, filter, out var error);
        if (filtered is null)
        {
            return RetrievalResults.Bad(error!);
        }

        var total = await filtered.CountAsync(cancellationToken);
        var after = position is null ? filtered : descending ? filtered.Where(l => l.Sequence < position) : filtered.Where(l => l.Sequence > position);
        var available = await after.CountAsync(cancellationToken);
        var ordered = descending ? after.OrderByDescending(l => l.Sequence) : after.OrderBy(l => l.Sequence);
        // No navigation joins here: with paging they make EF select every column, body included, in a subquery (R2.10).
        var rows = await ordered.Take(limit).Select(l => new Row(
            l.Id, l.Sequence, l.LogDate, l.Type, l.Status, l.Iteration, l.Origin, l.ContentLength,
            l.Content == null ? null : l.Content.Substring(0, PreviewSource),
            l.AgentId, l.ReviewAgentId, l.ResolvedAt, l.ResolvedBy)).ToListAsync(cancellationToken);
        var names = await AgentNamesAsync(db, rows.Select(r => r.AgentId), rows.Select(r => r.ReviewAgentId), cancellationToken);

        var items = rows.Select(r => new LogIndexItem(
            r.Id, r.Sequence, r.LogDate, AuthorOf(r.Origin, Name(names, r.AgentId), Name(names, r.ReviewAgentId)), r.Type, r.Status, r.Iteration, r.Origin,
            r.ContentLength, LogText.Preview(r.Head, r.Origin), urls.Log(r.Id), r.ResolvedAt is not null, r.ResolvedAt, r.ResolvedBy)).ToList();

        LogIndexPage Build(IReadOnlyList<LogIndexItem> page)
        {
            var remaining = available - page.Count;
            var next = remaining > 0 && page.Count > 0
                ? nextUrl(new RetrievalCursor(owner, top.ToString(System.Globalization.CultureInfo.InvariantCulture), page[^1].Sequence).Encode())
                : null;
            return new LogIndexPage(featureId, descending ? "desc" : "asc", total, page.Count, remaining, next, page);
        }

        // Shrinking cuts the served text and wraps it again, so a Manager preview keeps both markers (R2.11, A13).
        var heads = rows.ToDictionary(r => r.Id);
        var paged = CollectionPager.Page(items, page => RetrievalJson.Serialize(Build(page)),
            shrink: item => item with { Preview = LogText.Preview(heads[item.Id].Head, heads[item.Id].Origin, ShrunkPreviewChars) });
        return RetrievalResults.Ok(Build(paged.Items));
    }

    private static string? Name(Dictionary<Guid, string> names, Guid? id) => id is { } key && names.TryGetValue(key, out var name) ? name : null;

    /// <summary>Agent and review agent names by ID, read once per page.</summary>
    public static async Task<Dictionary<Guid, string>> AgentNamesAsync(DevCraftDbContext db, IEnumerable<Guid?> agentIds, IEnumerable<Guid?> reviewAgentIds, CancellationToken cancellationToken)
    {
        var agents = agentIds.OfType<Guid>().Distinct().ToList();
        var reviewers = reviewAgentIds.OfType<Guid>().Distinct().ToList();
        var names = new Dictionary<Guid, string>();
        if (agents.Count > 0)
        {
            foreach (var a in await db.Agents.AsNoTracking().Where(a => agents.Contains(a.Id)).Select(a => new { a.Id, a.Name }).ToListAsync(cancellationToken))
            {
                names[a.Id] = a.Name;
            }
        }

        if (reviewers.Count > 0)
        {
            foreach (var a in await db.ReviewAgents.AsNoTracking().Where(a => reviewers.Contains(a.Id)).Select(a => new { a.Id, a.Name }).ToListAsync(cancellationToken))
            {
                names[a.Id] = a.Name;
            }
        }

        return names;
    }

    private static IQueryable<FeatureLog>? Filter(IQueryable<FeatureLog> query, IndexFilter filter, out string? error)
    {
        error = null;
        if (filter.Iteration is { } iteration)
        {
            query = query.Where(l => l.Iteration == iteration);
        }

        if (!string.IsNullOrWhiteSpace(filter.Type))
        {
            if (!Enum.TryParse<LogType>(filter.Type, ignoreCase: true, out var type))
            {
                error = $"Unknown log type '{filter.Type}'. Use Start, Block, Complete or Comment.";
                return null;
            }

            query = query.Where(l => l.Type == type);
        }

        if (!string.IsNullOrWhiteSpace(filter.Status))
        {
            if (!Enum.TryParse<FeatureStatus>(filter.Status, ignoreCase: true, out var status))
            {
                error = $"Unknown status '{filter.Status}'.";
                return null;
            }

            query = query.Where(l => l.Status == status);
        }

        if (!string.IsNullOrWhiteSpace(filter.Author))
        {
            var author = filter.Author.Trim();
            if (string.Equals(author, "Operator", StringComparison.OrdinalIgnoreCase))
            {
                query = query.Where(l => l.AgentId == null && l.ReviewAgentId == null && (l.Origin == null || (l.Origin != LogAuthor.ManagerOrigin && l.Origin != LogAuthor.DevCraftOrigin)));
            }
            else if (string.Equals(author, LogAuthor.ManagerOrigin, StringComparison.OrdinalIgnoreCase)
                     || string.Equals(author, LogAuthor.Manager.DisplayName, StringComparison.OrdinalIgnoreCase))
            {
                query = query.Where(l => l.Origin == LogAuthor.ManagerOrigin);
            }
            else if (string.Equals(author, LogAuthor.DevCraft.DisplayName, StringComparison.OrdinalIgnoreCase))
            {
                query = query.Where(l => l.Origin == LogAuthor.DevCraftOrigin);
            }
            else
            {
                query = query.Where(l => (l.Agent != null && l.Agent.Name == author) || (l.ReviewAgent != null && l.ReviewAgent.Name == author));
            }
        }

        if (!string.IsNullOrEmpty(filter.Contains))
        {
            var text = filter.Contains;
            query = query.Where(l => l.Content != null && l.Content.Contains(text));
        }

        if (filter.From is { } from)
        {
            var utc = from.ToUniversalTime();
            query = query.Where(l => l.LogDate >= utc);
        }

        if (filter.To is { } to)
        {
            var utc = to.ToUniversalTime();
            query = query.Where(l => l.LogDate <= utc);
        }

        switch (filter.Resolution?.Trim().ToLowerInvariant())
        {
            case null or "" or "any":
                break;
            case "resolved":
                query = query.Where(l => l.ResolvedAt != null);
                break;
            case "unresolved":
                query = query.Where(l => l.ResolvedAt == null);
                break;
            default:
                error = "resolution must be resolved, unresolved or any.";
                return null;
        }

        return query;
    }

    /// <summary>One log entry in full, or one chunk of it (WI-132 R2.5).</summary>
    public static async Task<(IResult Result, ResourceChunk? Chunk)> EntryAsync(DevCraftDbContext db, RetrievalUrls urls, Guid logId, int offset, string? revision, CancellationToken cancellationToken)
    {
        var featureId = urls.FeatureId;
        var log = await db.FeatureLogs.AsNoTracking().Where(l => l.Id == logId && l.FeatureId == featureId)
            .Select(l => new
            {
                l.Id, l.Content, l.Origin, l.LogDate, l.Type, l.Status, l.Iteration, l.Sequence, l.ResolvedAt, l.ResolvedBy, l.ResolutionNote,
                AgentName = l.Agent == null ? null : l.Agent.Name,
                ReviewAgentName = l.ReviewAgent == null ? null : l.ReviewAgent.Name,
            })
            .FirstOrDefaultAsync(cancellationToken);
        if (log is null)
        {
            return (RetrievalResults.NotFound("No such log entry on this Feature."), null);
        }

        var metadata = new ResourceChunkMetadata(log.LogDate, AuthorOf(log.Origin, log.AgentName, log.ReviewAgentName), log.Type, log.Status,
            log.Iteration, log.Sequence, log.ResolvedAt is not null, log.ResolvedAt, log.ResolvedBy, log.ResolutionNote);
        var (chunk, refusal) = ChunkResponder.Slice(
            log.Id.ToString(), "log", $"Log entry {log.Sequence}", LogText.Served(log.Content, log.Origin), log.Origin, offset, revision,
            urls.Log(log.Id), (next, rev) => urls.LogChunk(log.Id, next, rev), metadata);
        return refusal is not null ? (refusal, null) : (RetrievalResults.Ok(chunk), chunk);
    }
}
