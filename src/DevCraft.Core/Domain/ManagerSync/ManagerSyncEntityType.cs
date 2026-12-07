namespace DevCraft.Core.Domain.ManagerSync;

/// <summary>
/// The eight record types sent to DevCraft Manager, in the order parents must reach the server (Research T1). Stored as
/// text; a <see cref="ManagerSyncRecord"/> is unique per type and source id.
/// </summary>
public enum ManagerSyncEntityType
{
    Projects,
    RepoGroups,
    Repos,
    WorkItems,
    WorkItemProjects,
    Features,
    FeatureDocs,
    FeatureLogs,
}
