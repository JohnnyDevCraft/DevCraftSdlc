using DevCraft.Core.Domain.ManagerSync;

namespace DevCraft.Core.ManagerSync;

/// <summary>An operator retry of held records (WI-151 TASK-054); build it with the factory methods.</summary>
public sealed record ManagerHoldRetryRequest(ManagerHoldRetryScope Scope, ManagerSyncRef? Record = null, Guid? ProjectId = null)
{
    public static ManagerHoldRetryRequest ForRecord(ManagerSyncEntityType type, Guid id) => new(ManagerHoldRetryScope.Record, new ManagerSyncRef(type, id));

    public static ManagerHoldRetryRequest ForProject(Guid projectId) => new(ManagerHoldRetryScope.Project, ProjectId: projectId);

    public static ManagerHoldRetryRequest All() => new(ManagerHoldRetryScope.All);
}
