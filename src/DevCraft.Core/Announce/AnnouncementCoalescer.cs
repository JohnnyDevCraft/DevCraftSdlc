namespace DevCraft.Core.Announce;

/// <summary>
/// Groups facts per Work Item into one utterance (WI-140 R5.7, Analysis A2): a batch is due after a 750 ms quiet period,
/// and never later than 2 s after its first fact, so an agent report, the Feature transition it causes and the roll-up
/// speak together while pull request creation seconds later speaks on its own. More than three Work Item creations from
/// one origin become one summary (A13): a due creation (with the Ready that AutoReady adds) is held while another creation
/// from the same origin is still pending, up to <see cref="BulkCap"/>, so an import that saves card by card still speaks
/// once (PR #15 review S1). Not thread-safe; one reader owns it.
/// </summary>
public sealed class AnnouncementCoalescer(TimeProvider time)
{
    public static readonly TimeSpan QuietPeriod = TimeSpan.FromMilliseconds(750);

    public static readonly TimeSpan Cap = TimeSpan.FromSeconds(2);

    public const int BulkThreshold = 3;

    /// <summary>The longest Work Item creations are held for a summary after the first becomes due.</summary>
    public static readonly TimeSpan BulkCap = TimeSpan.FromSeconds(5);

    private readonly Dictionary<Guid, Pending> _pending = [];

    private readonly Dictionary<AnnounceOrigin, Held> _held = [];

    private sealed class Pending(DateTimeOffset at)
    {
        public DateTimeOffset First { get; } = at;

        public DateTimeOffset Last { get; set; } = at;

        public List<AnnouncementEvent> Events { get; } = [];
    }

    /// <summary>Due creations held for a summary, per origin.</summary>
    private sealed class Held(DateTimeOffset at)
    {
        public DateTimeOffset First { get; } = at;

        public List<AnnouncementBatch> Batches { get; } = [];
    }

    public int PendingCount => _pending.Count + _held.Count;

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
        foreach (var creation in batches.Where(IsCreation).ToList())
        {
            var origin = creation.Events[0].Origin;
            if (!_held.TryGetValue(origin, out var held))
            {
                held = new Held(now);
                _held[origin] = held;
            }

            held.Batches.Add(creation);
            batches.Remove(creation);
        }

        var result = batches;
        foreach (var (origin, held) in _held.ToList())
        {
            var more = _pending.Values.Any(p => p.Events.Any(e => IsCreationEvent(e) && e.Origin == origin));
            if (more && now - held.First < BulkCap)
            {
                continue;
            }

            _held.Remove(origin);
            if (held.Batches.Count > BulkThreshold)
            {
                result.Add(new AnnouncementBatch(Guid.Empty, held.Batches.SelectMany(b => b.Events).ToList()) { BulkCount = held.Batches.Count, BulkOrigin = origin });
            }
            else
            {
                result.AddRange(held.Batches);
            }
        }

        return result;
    }

    private static bool IsCreationEvent(AnnouncementEvent e) => e.IsWorkItemChange && e.WorkItemFrom is null;

    /// <summary>A Work Item's creation, alone or with its move to Ready, from one origin.</summary>
    private static bool IsCreation(AnnouncementBatch batch) =>
        batch.Events.Any(IsCreationEvent)
        && batch.Events.All(e => IsCreationEvent(e) || (e.IsWorkItemChange && e.WorkItemTo == Domain.WorkItemStatus.Ready))
        && batch.Events.Select(e => e.Origin).Distinct().Count() == 1;
}
