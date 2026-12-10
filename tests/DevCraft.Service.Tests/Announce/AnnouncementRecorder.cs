using DevCraft.Core.Announce;
using Microsoft.Extensions.DependencyInjection;

namespace DevCraft.Service.Tests.Announce;

/// <summary>Records the facts the service's publisher accepts while it is alive (WI-140 service tests).</summary>
public sealed class AnnouncementRecorder : IDisposable
{
    private readonly AnnouncementPublisher _publisher;
    private readonly List<AnnouncementEvent> _events = [];

    public AnnouncementRecorder(ServiceFactory factory)
    {
        _publisher = factory.Services.GetRequiredService<AnnouncementPublisher>();
        _publisher.Accepted += Add;
    }

    /// <summary>The accepted facts of one Work Item, in order.</summary>
    public List<AnnouncementEvent> For(Guid workItemId)
    {
        lock (_events)
        {
            return _events.Where(e => e.WorkItemId == workItemId).ToList();
        }
    }

    public List<AnnouncementEvent> All()
    {
        lock (_events)
        {
            return _events.ToList();
        }
    }

    private void Add(AnnouncementEvent item)
    {
        lock (_events)
        {
            _events.Add(item);
        }
    }

    public void Dispose() => _publisher.Accepted -= Add;
}
