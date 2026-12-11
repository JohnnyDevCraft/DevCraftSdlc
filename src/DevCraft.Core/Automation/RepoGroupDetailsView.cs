namespace DevCraft.Core.Automation;

/// <summary>
/// A Repo Group with its working copies, for the group detail view (Req 21). The lock members (WI-143 R4.4, R4.11) are
/// appended and separate from each copy's availability: <see cref="LockLabel"/> is null when the group is unlocked.
/// </summary>
public sealed record RepoGroupDetailsView(
    Guid Id,
    string Name,
    string Path,
    bool ForPrs,
    int SortOrder,
    IReadOnlyList<RepoDetailRow> Repos,
    bool Locked = false,
    DateTime? LockedAt = null,
    string? LockNote = null,
    string? LockLabel = null);
