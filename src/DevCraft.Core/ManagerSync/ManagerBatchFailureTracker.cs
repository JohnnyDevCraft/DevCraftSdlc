using DevCraft.Core.Domain.ManagerSync;

namespace DevCraft.Core.ManagerSync;

/// <summary>
/// Counts consecutive cycles in which a batch of the same entity type got a 5xx while the heartbeat succeeded (A11). At
/// <see cref="Threshold"/> the failing batch is bisected and the record that fails is held. Counting by type, not by the
/// batch content, keeps the count while other records of the type are created or changed, so a poison record is isolated
/// even while agents keep writing. Counts live in memory: a restart starts them again, which only delays isolation.
/// </summary>
public sealed class ManagerBatchFailureTracker
{
    public const int Threshold = 3;

    private readonly Dictionary<ManagerSyncEntityType, int> _counts = [];
    private readonly Lock _gate = new();

    /// <summary>Counts one more failing cycle for this type and returns the count.</summary>
    public int RecordFailure(ManagerSyncEntityType type)
    {
        lock (_gate)
        {
            var count = _counts.GetValueOrDefault(type) + 1;
            _counts[type] = count;
            return count;
        }
    }

    public void Clear(ManagerSyncEntityType type)
    {
        lock (_gate)
        {
            _counts.Remove(type);
        }
    }

    /// <summary>After a cycle with a healthy heartbeat: types that did not fail in it lose their count ("consecutive").</summary>
    public void KeepOnly(IReadOnlyCollection<ManagerSyncEntityType> failedThisCycle)
    {
        lock (_gate)
        {
            foreach (var type in _counts.Keys.Where(k => !failedThisCycle.Contains(k)).ToList())
            {
                _counts.Remove(type);
            }
        }
    }
}
