using System.Data.Common;
using System.Runtime.CompilerServices;
using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using DevCraft.Core.Logging;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging;

namespace DevCraft.Core.Announce;

/// <summary>
/// Captures the committed facts every announcement comes from, centrally, after commit (WI-140 R5.1, Analysis A1): a
/// Feature or Work Item status change or creation, an accepted run report, and a resolver escalation. Facts are read in
/// <c>SavingChanges</c>, published after <c>SavedChanges</c>, or held until an open transaction commits and dropped if it
/// rolls back. A retried save replaces its pending facts, so it captures once. Nothing here ever throws into the save
/// (R5.10).
/// </summary>
public sealed class AnnouncementCaptureInterceptor(IAnnouncementSink sink, IServiceActivityLog? log = null, IClock? clock = null)
    : ISaveChangesInterceptor, IDbTransactionInterceptor
{
    private readonly IServiceActivityLog _log = log ?? NullServiceActivityLog.Instance;
    private readonly IClock _clock = clock ?? SystemClock.Instance;
    private readonly ConditionalWeakTable<DbContext, State> _states = new();

    private sealed class State
    {
        public List<AnnouncementEvent>? Pending { get; set; }

        public List<AnnouncementEvent> Held { get; } = [];

        /// <summary>
        /// Work Items whose Features changed status in this context's previous save: a change of the Work Item alone in the
        /// next save is its roll-up (FeatureWorkflow saves, then rolls up). Replaced on every save (PR #15 review S3).
        /// </summary>
        public HashSet<Guid> FeatureWorkItems { get; } = [];
    }

    public InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Capture(eventData.Context);
        return result;
    }

    public ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Capture(eventData.Context);
        return ValueTask.FromResult(result);
    }

    public int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        Saved(eventData.Context);
        return result;
    }

    public ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
    {
        Saved(eventData.Context);
        return ValueTask.FromResult(result);
    }

    public void SaveChangesFailed(DbContextErrorEventData eventData) => Guard(() =>
    {
        if (StateOf(eventData.Context) is { } state)
        {
            state.Pending = null;
        }
    });

    public Task SaveChangesFailedAsync(DbContextErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        SaveChangesFailed(eventData);
        return Task.CompletedTask;
    }

    public DbTransaction TransactionStarted(DbConnection connection, TransactionEndEventData eventData, DbTransaction result)
    {
        // A transaction disposed without a commit fires no rollback; anything still held from it is dropped here.
        Guard(() => StateOf(eventData.Context)?.Held.Clear());
        return result;
    }

    public ValueTask<DbTransaction> TransactionStartedAsync(DbConnection connection, TransactionEndEventData eventData, DbTransaction result, CancellationToken cancellationToken = default) =>
        ValueTask.FromResult(TransactionStarted(connection, eventData, result));

    public void TransactionCommitted(DbTransaction transaction, TransactionEndEventData eventData) => Committed(eventData.Context);

    public Task TransactionCommittedAsync(DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        Committed(eventData.Context);
        return Task.CompletedTask;
    }

    public void TransactionRolledBack(DbTransaction transaction, TransactionEndEventData eventData) => Drop(eventData.Context);

    public Task TransactionRolledBackAsync(DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        Drop(eventData.Context);
        return Task.CompletedTask;
    }

    public void TransactionFailed(DbTransaction transaction, TransactionErrorEventData eventData) => Drop(eventData.Context);

    public Task TransactionFailedAsync(DbTransaction transaction, TransactionErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        Drop(eventData.Context);
        return Task.CompletedTask;
    }

    private State? StateOf(DbContext? context) => context is null ? null : _states.GetValue(context, _ => new State());

    private void Capture(DbContext? context) => Guard(() =>
    {
        if (context is not DevCraftDbContext db)
        {
            return;
        }

        var state = StateOf(db)!;
        state.Pending = Facts(db, state);
    });

    private void Saved(DbContext? context) => Guard(() =>
    {
        var state = StateOf(context);
        if (state?.Pending is not { } pending)
        {
            return;
        }

        state.Pending = null;
        if (context!.Database.CurrentTransaction is not null)
        {
            state.Held.AddRange(pending);
            return;
        }

        Publish(pending);
    });

    private void Committed(DbContext? context) => Guard(() =>
    {
        if (context is null)
        {
            return;
        }

        var state = StateOf(context)!;
        var held = state.Held.ToList();
        state.Held.Clear();
        Publish(held);
    });

    private void Drop(DbContext? context) => Guard(() =>
    {
        if (context is null)
        {
            _log.Log(LogLevel.Warning, "Announce", "capture", "A transaction ended without its context; its announcements were dropped.");
            return;
        }

        var state = StateOf(context)!;
        state.Held.Clear();
        state.Pending = null;
    });

    private void Publish(List<AnnouncementEvent> events)
    {
        if (events.Count > 0)
        {
            sink.Publish(events);
        }
    }

    private void Guard(Action action)
    {
        try
        {
            action();
        }
        catch (Exception exception)
        {
            _log.Log(LogLevel.Warning, "Announce", "capture", $"An announcement could not be captured: {exception.Message}", exception);
        }
    }

    /// <summary>The facts in the context's pending changes (D2).</summary>
    private List<AnnouncementEvent> Facts(DevCraftDbContext db, State state)
    {
        db.ChangeTracker.DetectChanges();
        var scope = db.ChangeScope ?? ChangeScope.Current;
        var origin = scope?.Origin ?? AnnounceOrigin.Automation;
        var now = _clock.UtcNow;
        var facts = new List<AnnouncementEvent>();
        AnnouncementEvent New(AnnouncementFact fact, Guid workItemId, Guid? featureId, AnnounceOrigin from) =>
            new(Guid.NewGuid(), fact, workItemId, featureId, now, from) { RunId = scope?.RunId, AgentText = scope?.AgentText };

        var featureWorkItems = new HashSet<Guid>();
        foreach (var entry in db.ChangeTracker.Entries<Feature>())
        {
            var feature = entry.Entity;
            if (entry.State == EntityState.Added || (entry.State == EntityState.Modified && Changed(entry.Property(f => f.Status))))
            {
                FeatureStatus? from = entry.State == EntityState.Added ? null : entry.Property(f => f.Status).OriginalValue;
                var workItemId = feature.WorkItemId != Guid.Empty ? feature.WorkItemId : feature.WorkItem.Id;
                featureWorkItems.Add(workItemId);
                facts.Add(New(AnnouncementFact.StatusChange, workItemId, feature.Id, origin) with { FeatureFrom = from, FeatureTo = feature.Status });
            }

            if (entry.State == EntityState.Modified && feature.ResolutionEscalatedAt is { } escalatedAt
                && entry.Property(f => f.ResolutionEscalatedAt).OriginalValue != escalatedAt)
            {
                facts.Add(New(AnnouncementFact.ResolverEscalated, feature.WorkItemId, feature.Id, origin) with { EscalatedAt = escalatedAt, FeatureTo = feature.Status });
            }
        }

        foreach (var entry in db.ChangeTracker.Entries<FeatureMergeState>().Where(e => e.State is EntityState.Added or EntityState.Modified))
        {
            var newly = entry.Entity.NeedsPerson && (entry.State == EntityState.Added || !entry.Property(s => s.NeedsPerson).OriginalValue);
            if (newly && WorkItemOf(db, entry.Entity.FeatureId) is { } workItemId)
            {
                facts.Add(New(AnnouncementFact.MergeNeedsPerson, workItemId, entry.Entity.FeatureId, origin));
            }
        }

        foreach (var entry in db.ChangeTracker.Entries<WorkItem>())
        {
            var item = entry.Entity;
            if (entry.State == EntityState.Added || (entry.State == EntityState.Modified && Changed(entry.Property(w => w.Status))))
            {
                WorkItemStatus? from = entry.State == EntityState.Added ? null : entry.Property(w => w.Status).OriginalValue;
                // A Work Item change saved after (not with) a change of its Features is their roll-up (R5.2, TASK-046).
                var rollup = entry.State == EntityState.Modified && !featureWorkItems.Contains(item.Id) && state.FeatureWorkItems.Contains(item.Id)
                             && origin != AnnounceOrigin.Silent;
                facts.Add(New(AnnouncementFact.StatusChange, item.Id, null, rollup ? AnnounceOrigin.Rollup : origin) with { WorkItemFrom = from, WorkItemTo = item.Status });
            }
        }

        foreach (var entry in db.ChangeTracker.Entries<AgentRun>().Where(e => e.State == EntityState.Modified))
        {
            var run = entry.Entity;
            if (!run.Reported || entry.Property(r => r.Reported).OriginalValue || run.Outcome == AgentRunOutcome.Canceled || run.Kind == AgentRunKind.Summary)
            {
                continue;
            }

            var workItemId = run.WorkItemId ?? WorkItemOf(db, run.FeatureId);
            if (workItemId is null)
            {
                continue;
            }

            facts.Add(New(AnnouncementFact.ReportAccepted, workItemId.Value, run.FeatureId, origin) with
            {
                RunId = run.Id, RunKind = run.Kind, RunOutcome = run.Outcome, RunStatus = run.Status,
            });
        }

        state.FeatureWorkItems.Clear();
        state.FeatureWorkItems.UnionWith(featureWorkItems);
        return facts;
    }

    private static bool Changed<T>(PropertyEntry<Feature, T> property) => !Equals(property.OriginalValue, property.CurrentValue);

    private static bool Changed<T>(PropertyEntry<WorkItem, T> property) => !Equals(property.OriginalValue, property.CurrentValue);

    private static Guid? WorkItemOf(DevCraftDbContext db, Guid? featureId)
    {
        if (featureId is not { } id)
        {
            return null;
        }

        var tracked = db.ChangeTracker.Entries<Feature>().FirstOrDefault(e => e.Entity.Id == id)?.Entity;
        return tracked?.WorkItemId ?? db.Features.AsNoTracking().Where(f => f.Id == id).Select(f => (Guid?)f.WorkItemId).FirstOrDefault();
    }
}
