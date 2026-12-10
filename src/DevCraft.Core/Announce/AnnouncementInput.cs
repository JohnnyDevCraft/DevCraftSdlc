namespace DevCraft.Core.Announce;

/// <summary>
/// Everything the composer needs, as plain values (WI-140 R6): the Work Item, the batch's facts, each Feature's next
/// action, whether every agent slot is taken, and the Work Item's children. <see cref="NameFeatures"/> is set when the
/// Work Item has more than one Feature, so each sentence says which one it is about.
/// </summary>
public sealed record AnnouncementInput(
    int WorkItemNumber,
    string WorkItemName,
    IReadOnlyList<AnnouncementEvent> Events,
    IReadOnlyDictionary<Guid, AnnouncementFeature> Features,
    bool SlotsFull,
    AnnouncementChildren Children,
    bool NameFeatures = false);
