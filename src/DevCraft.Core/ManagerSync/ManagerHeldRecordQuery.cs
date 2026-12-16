using System.Globalization;
using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Data;
using DevCraft.Core.Domain.ManagerSync;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Core.ManagerSync;

/// <summary>
/// The paged, filtered held list (WI-151 TASK-102, R19, R20). Records come in dependency order, then by revision, which is
/// unique, so the keyset cursor <c>rank:revision</c> is stable while records are held or released. Each type is read in
/// chunks with its names and Projects, so the list never loads every held record at once. Reasons are redacted (TASK-107).
/// </summary>
public sealed class ManagerHeldRecordQuery(IDbContextFactory<DevCraftDbContext> factory, ManagerErrorRedactor redactor)
{
    private const int ChunkSize = 200;

    public const string BadCursor = "The cursor is not valid; start again from the first page.";

    public async Task<ManagerHeldPageView> ReadAsync(ManagerHeldFilter filter, CancellationToken cancellationToken = default)
    {
        if (!TryParse(filter.Cursor, out var after))
        {
            throw new ArgumentException(BadCursor, nameof(filter));
        }

        var size = Math.Clamp(filter.PageSize, 1, ManagerHeldFilter.MaxPageSize);
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        var items = new List<ManagerHeldItemView>(size);
        var last = after;
        var more = false;
        foreach (var type in ManagerSyncEntityTypes.DependencyOrder)
        {
            var rank = ManagerSyncEntityTypes.Rank(type);
            if ((filter.EntityType is { } only && only != type) || (after is { } a && rank < a.Rank))
            {
                continue;
            }

            var revision = after is { } start && start.Rank == rank ? start.Revision : long.MinValue;
            while (true)
            {
                var rows = await Held(db, type, filter.Kind)
                    .Where(r => r.Revision > revision)
                    .OrderBy(r => r.Revision)
                    .Take(ChunkSize)
                    .ToListAsync(cancellationToken);
                if (rows.Count == 0)
                {
                    break;
                }

                var views = await ViewsAsync(db, type, rows, cancellationToken);
                for (var i = 0; i < views.Count; i++)
                {
                    if (Matches(views[i], filter))
                    {
                        // A full page offers a next one only once another matching record is found, so a filtered
                        // "Next page" never opens empty (code review N3). The cursor stays on the last record read.
                        if (items.Count == size)
                        {
                            more = true;
                            break;
                        }

                        items.Add(views[i]);
                    }

                    last = (rank, rows[i].Revision);
                }

                if (more || rows.Count < ChunkSize)
                {
                    break;
                }

                revision = rows[^1].Revision;
            }

            if (more)
            {
                break;
            }
        }

        int? total = filter.NeedsRecordFacts ? null : await TotalAsync(db, filter, cancellationToken);
        return new ManagerHeldPageView(items, more && last is { } next ? Format(next) : null, total);
    }

    private static IQueryable<ManagerSyncRecord> Held(DevCraftDbContext db, ManagerSyncEntityType type, ManagerHoldKind? kind)
    {
        var query = db.ManagerSyncRecords.AsNoTracking().Where(r => r.EntityType == type && r.HeldReason != null && !r.Excluded);
        return kind is { } k ? query.Where(r => r.HoldKind == k) : query;
    }

    private static async Task<int> TotalAsync(DevCraftDbContext db, ManagerHeldFilter filter, CancellationToken cancellationToken)
    {
        var query = db.ManagerSyncRecords.AsNoTracking().Where(r => r.HeldReason != null && !r.Excluded);
        if (filter.EntityType is { } type)
        {
            query = query.Where(r => r.EntityType == type);
        }

        if (filter.Kind is { } kind)
        {
            query = query.Where(r => r.HoldKind == kind);
        }

        return await query.CountAsync(cancellationToken);
    }

    private async Task<List<ManagerHeldItemView>> ViewsAsync(DevCraftDbContext db, ManagerSyncEntityType type, List<ManagerSyncRecord> rows, CancellationToken cancellationToken)
    {
        var ids = rows.Select(r => r.SourceId).ToList();
        var names = await ManagerHeldRecordNames.ReadAsync(db, type, ids, cancellationToken);
        var projects = await ManagerRecordProjects.ReadAsync(db, type, ids, cancellationToken);
        var projectNames = await ManagerRecordProjects.NamesAsync(db, [.. projects.Values.OfType<Guid>().Distinct()], cancellationToken);
        return [.. rows.Select(r =>
        {
            var project = projects.GetValueOrDefault(r.SourceId);
            return new ManagerHeldItemView(
                type,
                r.SourceId,
                names.GetValueOrDefault(r.SourceId),
                project,
                project is { } p ? projectNames.GetValueOrDefault(p) : null,
                redactor.Redact(r.HeldReason) ?? "",
                r.HoldKind,
                r.HoldAttempts,
                ManagerSyncTime.Utc(r.NextAttemptAt));
        })];
    }

    private static bool Matches(ManagerHeldItemView view, ManagerHeldFilter filter)
    {
        if (filter.ProjectId is { } project && view.ProjectId != project)
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(filter.Reason) && !view.Reason.Contains(filter.Reason.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(filter.Text))
        {
            return true;
        }

        var text = filter.Text.Trim();
        return view.DisplayName?.Contains(text, StringComparison.OrdinalIgnoreCase) == true
               || view.ProjectName?.Contains(text, StringComparison.OrdinalIgnoreCase) == true
               || view.SourceId.ToString().Contains(text, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>True for a blank cursor or one this query issued; lets a caller refuse a bad cursor before the query runs.</summary>
    public static bool IsValidCursor(string? cursor) => TryParse(cursor, out _);

    private static string Format((int Rank, long Revision) cursor) =>
        string.Create(CultureInfo.InvariantCulture, $"{cursor.Rank}:{cursor.Revision}");

    private static bool TryParse(string? cursor, out (int Rank, long Revision)? after)
    {
        after = null;
        if (string.IsNullOrWhiteSpace(cursor))
        {
            return true;
        }

        var parts = cursor.Split(':');
        if (parts.Length == 2
            && int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var rank)
            && long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var revision))
        {
            after = (rank, revision);
            return true;
        }

        return false;
    }
}
