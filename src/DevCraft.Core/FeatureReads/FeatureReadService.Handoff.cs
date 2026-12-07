using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Core.FeatureReads;

public sealed partial class FeatureReadService
{
    private const int HandoffPageItems = 50;

    /// <summary>
    /// The handoff for a run of this Feature (WI-8 TASK-504, TASK-506): without a run ID, the Feature's active run, else
    /// the kind its status implies. Pages fill to the budget; only the page's rows have their content read, for lengths.
    /// </summary>
    public async Task<ReadResult<HandoffPage>> HandoffAsync(Guid featureId, Guid? runId, string? cursor, CancellationToken cancellationToken = default)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        var feature = await db.Features.AsNoTracking().FirstOrDefaultAsync(f => f.Id == featureId, cancellationToken);
        if (feature is null)
        {
            return ReadResult<HandoffPage>.NotFound(FeatureNotFound);
        }

        var run = await CurrentRun(db, featureId, runId, cancellationToken);
        if (runId is not null && run is null)
        {
            return ReadResult<HandoffPage>.NotFound(RunNotFound);
        }

        var plan = await new HandoffResolver(db).ResolveAsync(feature, run, cancellationToken);
        var start = 0;
        if (cursor is not null)
        {
            switch (cursors.Read(cursor, featureId, plan.FilterHash(), out var position))
            {
                case CursorCheck.Expired:
                    return ReadResult<HandoffPage>.Invalid("The cursor was issued before the service restarted. Read the handoff again from the first page.", CursorExpired);
                case CursorCheck.Invalid:
                    return ReadResult<HandoffPage>.Invalid("The cursor is not valid for this handoff. Read the handoff again from the first page.", InvalidCursor);
            }

            var index = plan.Entries.ToList().FindIndex(e => e.Row.Id == position.Id);
            if (index < 0)
            {
                return ReadResult<HandoffPage>.Invalid("The cursor is not valid for this handoff. Read the handoff again from the first page.", InvalidCursor);
            }

            start = index + 1;
        }

        var candidates = plan.Entries.Skip(start).Take(HandoffPageItems).ToList();
        var ids = candidates.Select(e => e.Row.Id).ToList();
        var contents = await db.FeatureLogs.AsNoTracking().Where(l => l.FeatureId == featureId && ids.Contains(l.Id))
            .Select(l => new { l.Id, l.Content }).ToDictionaryAsync(l => l.Id, l => l.Content, cancellationToken);
        var hash = plan.FilterHash();
        var empty = new HandoffPage(plan.RunId, plan.RunKind, plan.BoundaryLogId, plan.BoundaryCertain, plan.BoundaryReason, plan.ReturnInstructionId,
            plan.RunStartLogId, plan.NewestLogId, plan.Entries.Count, [], false, null, BudgetInfo.Current);
        var items = new List<HandoffItem>();
        foreach (var entry in candidates)
        {
            items.Add(HandoffItemOf(featureId, entry, contents.GetValueOrDefault(entry.Row.Id)));
            var page = empty with { Items = items, HasMore = true, NextCursor = cursors.Issue(featureId, hash, entry.Row.LogDate, entry.Row.Id) };
            if (!ResponseBudget.Fits(ServiceJson.Serialize(page)) && items.Count > 1)
            {
                items.RemoveAt(items.Count - 1);
                break;
            }
        }

        var hasMore = start + items.Count < plan.Entries.Count;
        var last = items.Count > 0 ? plan.Entries[start + items.Count - 1].Row : null;
        return ReadResult<HandoffPage>.Ok(empty with
        {
            Items = items,
            HasMore = hasMore,
            NextCursor = hasMore && last is not null ? cursors.Issue(featureId, hash, last.LogDate, last.Id) : null,
        });
    }

    private HandoffItem HandoffItemOf(Guid featureId, HandoffEntry entry, string? content)
    {
        var row = entry.Row;
        var author = IsRemote(row.Origin) ? Workflow.LogAuthor.Manager.DisplayName : row.AgentName ?? row.ReviewAgentName ?? "Operator";
        return new HandoffItem(row.Id, row.LogDate, row.Type, row.Status, author, row.Origin, ServedText.For(content, row.Origin, token).Length,
            entry.Reason, entry.AfterRunStart, entry.BeforeBoundary, IsRemote(row.Origin), FeatureReadRoutes.LogEntry(featureId, row.Id));
    }

    /// <summary>The run a handoff or bootstrap is for: the given run of this Feature, else the Feature's active run.</summary>
    private static async Task<AgentRun?> CurrentRun(DevCraftDbContext db, Guid featureId, Guid? runId, CancellationToken cancellationToken) =>
        runId is { } id
            ? await db.AgentRuns.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id && r.FeatureId == featureId, cancellationToken)
            : await db.AgentRuns.AsNoTracking().Where(r => r.FeatureId == featureId && r.EndedAt == null)
                .OrderByDescending(r => r.StartedAt).FirstOrDefaultAsync(cancellationToken);
}
