namespace DevCraft.Core.Announce;

/// <summary>
/// Related facts spoken as one utterance (WI-140 R5.7): one Work Item's facts from one quiet window, or a bulk creation
/// summary across several Work Items (Analysis A13), with <see cref="BulkCount"/> set.
/// </summary>
public sealed record AnnouncementBatch(Guid WorkItemId, IReadOnlyList<AnnouncementEvent> Events)
{
    public int BulkCount { get; init; }

    public AnnounceOrigin BulkOrigin { get; init; }

    public bool IsBulk => BulkCount > 0;
}
