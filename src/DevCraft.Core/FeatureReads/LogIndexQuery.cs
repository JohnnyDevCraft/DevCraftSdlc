using System.Linq.Expressions;
using DevCraft.Core.Domain;
using DevCraft.Core.Workflow;

namespace DevCraft.Core.FeatureReads;

/// <summary>
/// The log index as SQL (WI-8 TASK-202, TASK-203): Feature, filters and keyset in the WHERE clause, ordered by
/// <c>(LogDate, Id)</c> and limited. NULL dates sort as the oldest on every provider, and the keyset predicate names
/// them explicitly so they are never dropped. Guids are compared by the database, never in .NET.
/// </summary>
public static class LogIndexQuery
{
    public static readonly Expression<Func<FeatureLog, LogRow>> Row = l => new LogRow(
        l.Id, l.Type, l.Status, l.Content, l.LogDate, l.AgentProcessId, l.AgentId, l.ReviewAgentId, l.Origin,
        l.Agent != null ? l.Agent.Name : null, l.ReviewAgent != null ? l.ReviewAgent.Name : null);

    /// <summary>The rows of one page: at most <paramref name="take"/>, after <paramref name="cursor"/> in the requested order.</summary>
    public static IQueryable<FeatureLog> Page(IQueryable<FeatureLog> logs, Guid featureId, LogIndexRequest request, CursorPosition? cursor,
        int take, CursorPosition? afterEntry = null, CursorPosition? beforeEntry = null)
    {
        var query = Filtered(logs, featureId, request, afterEntry, beforeEntry);
        if (cursor is not null)
        {
            query = request.Descending ? Older(query, cursor) : Newer(query, cursor);
        }

        return Ordered(query, request.Descending).Take(take);
    }

    public static IQueryable<FeatureLog> Filtered(IQueryable<FeatureLog> logs, Guid featureId, LogIndexRequest request,
        CursorPosition? afterEntry = null, CursorPosition? beforeEntry = null)
    {
        var query = logs.Where(l => l.FeatureId == featureId);
        if (request.Type is { } type)
        {
            query = query.Where(l => l.Type == type);
        }

        if (request.Status is { } status)
        {
            query = query.Where(l => l.Status == status);
        }

        if (request.Origin is { } origin)
        {
            query = query.Where(l => l.Origin == origin);
        }

        query = request.Author switch
        {
            LogAuthorFilter.Manager => query.Where(l => l.Origin == LogAuthor.ManagerOrigin),
            LogAuthorFilter.Agent => query.Where(l => (l.Origin == null || l.Origin != LogAuthor.ManagerOrigin) && l.AgentId != null),
            LogAuthorFilter.Review => query.Where(l => (l.Origin == null || l.Origin != LogAuthor.ManagerOrigin) && l.AgentId == null && l.ReviewAgentId != null),
            LogAuthorFilter.Operator => query.Where(l => (l.Origin == null || l.Origin != LogAuthor.ManagerOrigin) && l.AgentId == null && l.ReviewAgentId == null),
            _ => query,
        };

        if (afterEntry is not null)
        {
            query = Newer(query, afterEntry);
        }
        else if (request.After?.Date is { } afterDate)
        {
            query = query.Where(l => l.LogDate > afterDate);
        }

        if (beforeEntry is not null)
        {
            query = Older(query, beforeEntry);
        }
        else if (request.Before?.Date is { } beforeDate)
        {
            query = query.Where(l => l.LogDate < beforeDate || l.LogDate == null);
        }

        return query;
    }

    public static IQueryable<FeatureLog> Ordered(IQueryable<FeatureLog> query, bool descending) =>
        descending
            ? query.OrderByDescending(l => l.LogDate).ThenByDescending(l => l.Id)
            : query.OrderBy(l => l.LogDate).ThenBy(l => l.Id);

    /// <summary>Entries before <paramref name="position"/> in log order; NULL dates are the oldest.</summary>
    public static IQueryable<FeatureLog> Older(IQueryable<FeatureLog> query, CursorPosition position)
    {
        var id = position.Id;
        if (position.Date is { } date)
        {
            return query.Where(l => l.LogDate < date || (l.LogDate == date && l.Id.CompareTo(id) < 0) || l.LogDate == null);
        }

        return query.Where(l => l.LogDate == null && l.Id.CompareTo(id) < 0);
    }

    /// <summary>Entries after <paramref name="position"/> in log order; NULL dates are the oldest.</summary>
    public static IQueryable<FeatureLog> Newer(IQueryable<FeatureLog> query, CursorPosition position)
    {
        var id = position.Id;
        if (position.Date is { } date)
        {
            return query.Where(l => l.LogDate > date || (l.LogDate == date && l.Id.CompareTo(id) > 0));
        }

        return query.Where(l => (l.LogDate == null && l.Id.CompareTo(id) > 0) || l.LogDate != null);
    }
}
