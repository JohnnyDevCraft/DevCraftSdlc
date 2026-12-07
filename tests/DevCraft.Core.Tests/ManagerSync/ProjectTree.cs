using DevCraft.Core.Domain;
using DevCraft.Core.Domain.ManagerSync;

namespace DevCraft.Core.Tests.ManagerSync;

/// <summary>One seeded project and everything that hangs off it, from <see cref="ManagerSyncDb.AddTree"/>.</summary>
internal sealed record ProjectTree(Project Project, WorkItem WorkItem, Repo Repo, WorkItemProject Link, Feature Feature, FeatureDoc Doc, FeatureLog Log)
{
    /// <summary>The records that depend on the project (R25a): its repo, link, feature, document and log.</summary>
    public IEnumerable<(ManagerSyncEntityType Type, Guid Id)> Dependents =>
    [
        (ManagerSyncEntityType.Repos, Repo.Id),
        (ManagerSyncEntityType.WorkItemProjects, Link.Id),
        (ManagerSyncEntityType.Features, Feature.Id),
        (ManagerSyncEntityType.FeatureDocs, Doc.Id),
        (ManagerSyncEntityType.FeatureLogs, Log.Id),
    ];
}
