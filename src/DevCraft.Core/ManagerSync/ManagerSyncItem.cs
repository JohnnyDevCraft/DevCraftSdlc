namespace DevCraft.Core.ManagerSync;

/// <summary>
/// A local record projected for Manager: its DTO, the DTO's canonical hash and the parents that must reach Manager first
/// (Research T1 order). Parents with no value (an optional repo or repo group) are left out.
/// </summary>
public sealed record ManagerSyncItem(ManagerSyncRef Ref, object Dto, string DtoHash, IReadOnlyList<ManagerSyncRef> Parents);
