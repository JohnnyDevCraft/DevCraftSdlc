namespace DevCraft.Core.Announce;

/// <summary>
/// Groups facts per Work Item into one utterance (WI-140 R5.7, Analysis A2): a batch is due after a 750 ms quiet period,
/// and never later than 2 s after its first fact, so an agent report, the Feature transition it causes and the roll-up
/// speak together while pull request creation seconds later speaks on its own. More than three Work Item creations from
/// one origin due together become one summary (A13). Not thread-safe; one reader owns it.
/// </summary>
public sealed class AnnouncementCoalescer(TimeProvider time)
{
    public static readonly TimeSpan QuietPeriod = TimeSpan.FromMilliseconds(750);

    public static readonly TimeSpan Cap = TimeSpan.FromSeconds(2);

    public const int BulkThreshold = 3;

    private readonly Dictionary<Guid, Pending> _pending = [];

    private sealed class Pending(DateTimeOffset at)
    {
        public DateTimeOffset First { get; } = at;

        public DateTimeOffset Last { get; set; } = at;

        public List<AnnouncementEvent> Events { get; } = [];
    }

    public int PendingCount => _pending.Count;

    public void Add(AnnouncementEvent item)
    {
        var now = time.GetUtcNow();
        if (!_pending.TryGetValue(item.WorkItemId, out var pending))
        {
            pending = new Pending(now);
            _pending[item.WorkItemId] = pending;
        }

        pending.Last = now;
        pending.Events.Add(item);
    }

    /// <summary>The batches whose window closed, oldest first; they leave the coalescer.</summary>
    public IReadOnlyList<AnnouncementBatch> Due()
    {
        var now = time.GetUtcNow();
        var due = _pending.Where(p => now - p.Value.Last >= QuietPeriod || now - p.Value.First >= Cap)
            .OrderBy(p => p.Value.First)
            .ToList();
        foreach (var (id, _) in due)
        {
            _pending.Remove(id);
        }

        var batches = due.Select(p => new AnnouncementBatch(p.Key, p.Value.Events.ToList())).ToList();
        var result = new List<AnnouncementBatch>();
        foreach (var creations in batches.Where(IsCreationOnly).GroupBy(b => b.Events[0].Origin).Where(g => g.Count() > BulkThreshold))
        {
            var list = creations.ToList();
            batches.RemoveAll(list.Contains);
            result.Add(new AnnouncementBatch(Guid.Empty, list.SelectMany(b => b.Events).ToList()) { BulkCount = list.Count, BulkOrigin = creations.Key });
        }

        result.InsertRange(0, batches);
        return result;
    }

    private static bool IsCreationOnly(AnnouncementBatch batch) =>
        batch.Events.All(e => e.IsWorkItemChange && e.WorkItemFrom is null)
        && batch.Events.Select(e => e.Origin).Distinct().Count() == 1;
}
