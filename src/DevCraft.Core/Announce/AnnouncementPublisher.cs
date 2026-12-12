using System.Threading.Channels;
using DevCraft.Core.Logging;
using Microsoft.Extensions.Logging;

namespace DevCraft.Core.Announce;

/// <summary>
/// The sink every captured fact goes to (WI-140 R5.5, R5.6). Until <see cref="Start"/> nothing is accepted, so history and
/// start-up writes are never spoken. Silent facts are dropped. A safety net drops repeats without silencing real ones
/// (Analysis A7): the same event ID; a status change equal to the entity's last published transition; a run's report
/// once; an escalation once per value. Memory is bounded. Accepted facts go to a bounded channel without blocking.
/// </summary>
public sealed class AnnouncementPublisher(IServiceActivityLog? log = null) : IAnnouncementSink
{
    public const int Remembered = 500;

    private readonly IServiceActivityLog _log = log ?? NullServiceActivityLog.Instance;
    private readonly Lock _gate = new();
    private readonly Channel<AnnouncementEvent> _channel = Channel.CreateBounded<AnnouncementEvent>(
        new BoundedChannelOptions(1_000) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true });

    private readonly BoundedSet<Guid> _eventIds = new(Remembered * 4);
    private readonly BoundedSet<Guid> _reportedRuns = new(Remembered);
    private readonly BoundedSet<(Guid, DateTime?)> _escalations = new(Remembered);
    private readonly BoundedMap<Guid, (string? From, string? To, Guid? RunId)> _lastTransition = new(Remembered);
    private volatile bool _started;

    /// <summary>Raised for every accepted fact, after de-duplication (tests and diagnostics).</summary>
    public event Action<AnnouncementEvent>? Accepted;

    public ChannelReader<AnnouncementEvent> Reader => _channel.Reader;

    public bool Started => _started;

    /// <summary>Called once the service has started: live commits from now on are announced (R5.6).</summary>
    public void Start() => _started = true;

    public void Publish(IReadOnlyList<AnnouncementEvent> events)
    {
        try
        {
            if (!_started)
            {
                return;
            }

            foreach (var item in events)
            {
                if (Accept(item))
                {
                    _channel.Writer.TryWrite(item);
                    Accepted?.Invoke(item);
                }
            }
        }
        catch (Exception exception)
        {
            _log.Log(LogLevel.Warning, "Announce", "publish", $"An announcement could not be published: {exception.Message}", exception);
        }
    }

    private bool Accept(AnnouncementEvent item)
    {
        if (item.Origin == AnnounceOrigin.Silent)
        {
            return false;
        }

        lock (_gate)
        {
            if (!_eventIds.Add(item.EventId))
            {
                return false;
            }

            switch (item.Fact)
            {
                case AnnouncementFact.ReportAccepted:
                    return item.RunId is not { } runId || _reportedRuns.Add(runId);
                case AnnouncementFact.ResolverEscalated:
                    return _escalations.Add((item.FeatureId ?? item.WorkItemId, item.EscalatedAt));
                // Saved only when it becomes true, so each one is new.
                case AnnouncementFact.MergeNeedsPerson:
                    return true;
                default:
                    var entity = item.FeatureId ?? item.WorkItemId;
                    var transition = item.IsWorkItemChange
                        ? (item.WorkItemFrom?.ToString(), item.WorkItemTo?.ToString(), item.RunId)
                        : (item.FeatureFrom?.ToString(), item.FeatureTo?.ToString(), item.RunId);
                    if (_lastTransition.TryGet(entity, out var last) && last == transition)
                    {
                        return false;
                    }

                    _lastTransition.Set(entity, transition);
                    return true;
            }
        }
    }
}
