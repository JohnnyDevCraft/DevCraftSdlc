using DevCraft.Core.Domain.ManagerSync;

namespace DevCraft.Core.ManagerSync;

/// <summary>
/// Filters and paging for the held list (WI-151 TASK-102). <see cref="Reason"/> and <see cref="Text"/> match without regard
/// to case; <see cref="Text"/> matches the record's name, its Project's name or its source ID.
/// </summary>
public sealed record ManagerHeldFilter(
    ManagerSyncEntityType? EntityType = null,
    Guid? ProjectId = null,
    string? Reason = null,
    ManagerHoldKind? Kind = null,
    string? Text = null,
    string? Cursor = null,
    int PageSize = ManagerHeldFilter.DefaultPageSize)
{
    public const int DefaultPageSize = 50;

    public const int MaxPageSize = 200;

    public bool NeedsRecordFacts => ProjectId is not null || !string.IsNullOrWhiteSpace(Reason) || !string.IsNullOrWhiteSpace(Text);
}
