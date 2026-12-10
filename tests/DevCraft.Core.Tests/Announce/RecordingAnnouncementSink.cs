using DevCraft.Core.Announce;

namespace DevCraft.Core.Tests.Announce;

internal sealed class RecordingAnnouncementSink : IAnnouncementSink
{
    public List<AnnouncementEvent> Events { get; } = [];

    public bool Throw { get; set; }

    public void Publish(IReadOnlyList<AnnouncementEvent> events)
    {
        if (Throw)
        {
            throw new InvalidOperationException("sink down");
        }

        Events.AddRange(events);
    }
}
