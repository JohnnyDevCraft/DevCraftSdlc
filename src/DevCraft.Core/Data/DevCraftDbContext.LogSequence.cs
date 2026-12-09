using DevCraft.Core.Domain;
using DevCraft.Core.Retrieval;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Core.Data;

/// <summary>
/// Every new Feature log entry gets the next per-Feature sequence and its served content length when it is saved
/// (WI-132 R2.1, TASK-060), whatever code path created it. A concurrent writer that took the same sequence makes the
/// save fail on the unique index; it is then retried once with fresh sequences (TEST-062).
/// </summary>
public partial class DevCraftDbContext
{
    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        var assigned = PrepareLogs(fresh: false);
        try
        {
            return base.SaveChanges(acceptAllChangesOnSuccess);
        }
        catch (DbUpdateException) when (assigned)
        {
            PrepareLogs(fresh: true);
            return base.SaveChanges(acceptAllChangesOnSuccess);
        }
        finally
        {
            _assignedHere.Clear();
        }
    }

    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        var assigned = PrepareLogs(fresh: false);
        try
        {
            return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        }
        catch (DbUpdateException) when (assigned)
        {
            PrepareLogs(fresh: true);
            return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        }
        finally
        {
            _assignedHere.Clear();
        }
    }

    /// <summary>Sets lengths and assigns sequences; true when any sequence was assigned here.</summary>
    private bool PrepareLogs(bool fresh)
    {
        var entries = ChangeTracker.Entries<FeatureLog>().Where(e => e.State is EntityState.Added or EntityState.Modified).ToList();
        foreach (var entry in entries)
        {
            if (entry.State == EntityState.Added || entry.Property(l => l.Content).IsModified)
            {
                entry.Entity.ContentLength = LogText.Served(entry.Entity).Length;
            }
        }

        var added = entries.Where(e => e.State == EntityState.Added).Select(e => e.Entity).ToList();
        // A retry reassigns the sequences this context assigned, against the stored maximum the other writer raised.
        var pending = added.Where(l => l.Sequence <= 0 || (fresh && _assignedHere.Contains(l))).ToList();
        if (pending.Count == 0)
        {
            return false;
        }

        foreach (var group in pending.GroupBy(l => l.FeatureId))
        {
            var featureId = group.Key;
            var stored = FeatureLogs.AsNoTracking().Where(l => l.FeatureId == featureId).Max(l => (long?)l.Sequence) ?? 0;
            var local = added.Where(l => l.FeatureId == featureId && !group.Contains(l)).Max(l => (long?)l.Sequence) ?? 0;
            var next = Math.Max(stored, local);
            foreach (var log in group.OrderBy(l => l.LogDate ?? DateTime.MinValue))
            {
                log.Sequence = ++next;
                _assignedHere.Add(log);
            }
        }

        return true;
    }

    private readonly HashSet<FeatureLog> _assignedHere = new(ReferenceEqualityComparer.Instance);
}
