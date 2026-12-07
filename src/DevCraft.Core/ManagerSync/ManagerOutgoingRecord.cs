using System.Text.Json.Nodes;

namespace DevCraft.Core.ManagerSync;

/// <summary>
/// One record ready to send: the revision it carries, whether it is a tombstone, and its allowlisted DTO as JSON
/// (<see cref="Data"/> is null for a tombstone). <see cref="Name"/> is the record's display name for held reasons (R22).
/// <see cref="Parents"/> are the records that must reach Manager first; a session does not send a record whose parent it
/// held (R22, R25a). Tombstones carry none. <see cref="Probe"/> marks a record still held for a 5xx whose retry window has
/// ended: it is sent alone after the rest of its type and held again if it still fails (PR #8 review 3, item 1).
/// </summary>
public sealed record ManagerOutgoingRecord(
    ManagerSyncRef Ref,
    long Revision,
    bool Deleted,
    DateTime? DeletedAt,
    JsonObject? Data,
    string? Name,
    IReadOnlyList<ManagerSyncRef>? Parents = null,
    bool Probe = false);
