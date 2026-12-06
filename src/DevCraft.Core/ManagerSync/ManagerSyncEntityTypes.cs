using DevCraft.Core.Domain.ManagerSync;

namespace DevCraft.Core.ManagerSync;

/// <summary>Manager's <c>entity_type</c> names and the order parents must reach the server (Research T1).</summary>
public static class ManagerSyncEntityTypes
{
    /// <summary>Projects, repo groups, repos, work items, links, features, docs, logs; tombstones go in reverse.</summary>
    public static readonly IReadOnlyList<ManagerSyncEntityType> DependencyOrder =
    [
        ManagerSyncEntityType.Projects,
        ManagerSyncEntityType.RepoGroups,
        ManagerSyncEntityType.Repos,
        ManagerSyncEntityType.WorkItems,
        ManagerSyncEntityType.WorkItemProjects,
        ManagerSyncEntityType.Features,
        ManagerSyncEntityType.FeatureDocs,
        ManagerSyncEntityType.FeatureLogs,
    ];

    public static string WireName(ManagerSyncEntityType type) => type switch
    {
        ManagerSyncEntityType.Projects => "projects",
        ManagerSyncEntityType.RepoGroups => "repo_groups",
        ManagerSyncEntityType.Repos => "repos",
        ManagerSyncEntityType.WorkItems => "work_items",
        ManagerSyncEntityType.WorkItemProjects => "work_item_projects",
        ManagerSyncEntityType.Features => "features",
        ManagerSyncEntityType.FeatureDocs => "feature_docs",
        ManagerSyncEntityType.FeatureLogs => "feature_logs",
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, null),
    };

    /// <summary>The position of <paramref name="type"/> in <see cref="DependencyOrder"/>.</summary>
    public static int Rank(ManagerSyncEntityType type) => type switch
    {
        ManagerSyncEntityType.Projects => 0,
        ManagerSyncEntityType.RepoGroups => 1,
        ManagerSyncEntityType.Repos => 2,
        ManagerSyncEntityType.WorkItems => 3,
        ManagerSyncEntityType.WorkItemProjects => 4,
        ManagerSyncEntityType.Features => 5,
        ManagerSyncEntityType.FeatureDocs => 6,
        ManagerSyncEntityType.FeatureLogs => 7,
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, null),
    };

    /// <summary>A short label for held reasons and status, for example "work item".</summary>
    public static string Label(ManagerSyncEntityType type) => WireName(type).TrimEnd('s').Replace('_', ' ');
}
