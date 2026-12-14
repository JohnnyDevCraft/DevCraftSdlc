namespace DevCraft.Core.ManagerSync.Api;

/// <summary>
/// Which record Manager refused and why, from a reason-coded 422 (WI-151 R9). <see cref="EntityType"/> is Manager's wire
/// name (for example <c>features</c>). The parent is set only for <see cref="ManagerRejectionReason.MissingParent"/>, and only
/// when Manager named one.
/// </summary>
public sealed record ManagerRecordRejection(
    string EntityType,
    Guid SourceId,
    ManagerRejectionReason Reason,
    string? ParentEntityType = null,
    Guid? ParentSourceId = null);
