namespace DevCraft.Core.ManagerSync;

/// <summary>
/// Counts consecutive cycles in which the same batch content (its payload hash) got a 5xx while the heartbeat succeeded
/// (A11). At <see cref="Threshold"/> the batch is bisected and the record that fails is held. Counts live in memory: a
/// restart starts them again, which only delays isolation.
/// </summary>
public sealed class ManagerBatchFailureTracker
{
    public const int Threshold = 3;

    private readonly Dictionary<string, int> _counts = new(StringComparer.Ordinal);
    private readonly Lock _gate = new();

    /// <summary>Counts one more failing cycle for this content and returns the count.</summary>
    public int RecordFailure(string payloadHash)
    {
        lock (_gate)
        {
            var count = _counts.GetValueOrDefault(payloadHash) + 1;
            _counts[payloadHash] = count;
            return count;
        }
    }

    public void Clear(string payloadHash)
    {
        lock (_gate)
        {
            _counts.Remove(payloadHash);
        }
    }

    /// <summary>After a cycle with a healthy heartbeat: content that did not fail in it loses its count ("consecutive").</summary>
    public void KeepOnly(IReadOnlyCollection<string> failedThisCycle)
    {
        lock (_gate)
        {
            foreach (var hash in _counts.Keys.Where(k => !failedThisCycle.Contains(k)).ToList())
            {
                _counts.Remove(hash);
            }
        }
    }
}
