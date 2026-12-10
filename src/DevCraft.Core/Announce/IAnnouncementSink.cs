namespace DevCraft.Core.Announce;

/// <summary>Receives committed facts; must never block or throw into the save that produced them (WI-140 R5.10).</summary>
public interface IAnnouncementSink
{
    void Publish(IReadOnlyList<AnnouncementEvent> events);
}
