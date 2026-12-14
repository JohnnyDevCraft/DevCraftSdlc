using DevCraft.Core.Data;
using DevCraft.Core.Domain.ManagerSync;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Core.ManagerSync;

/// <summary>
/// Which records stay on this machine (WI-151 TASK-078, R16, R17), worked out once per scan from the tables. A Project is
/// excluded when it has no remote and the operator has not turned on "Sync without a remote". Its Repos, Work Item links
/// and Features are excluded with it, and the documents and logs of those Features. A Work Item is excluded only when it has
/// links, every one of them points to an excluded Project, and it has no Feature on an eligible Project (D2). Repo Groups
/// are never excluded. Only IDs are read.
/// </summary>
public sealed class ManagerSyncEligibility
{
    private readonly Dictionary<ManagerSyncRef, Guid> _excluded;

    private ManagerSyncEligibility(Dictionary<ManagerSyncRef, Guid> excluded) => _excluded = excluded;

    /// <summary>Nothing excluded.</summary>
    public static ManagerSyncEligibility None { get; } = new([]);

    public int Count => _excluded.Count;

    /// <summary>Every excluded record.</summary>
    public IEnumerable<ManagerSyncRef> Excluded => _excluded.Keys;

    public bool IsExcluded(ManagerSyncRef record) => _excluded.ContainsKey(record);

    /// <summary>The excluded Project that excludes <paramref name="record"/>, or null when it is eligible.</summary>
    public Guid? ExcludedBy(ManagerSyncRef record) => _excluded.TryGetValue(record, out var project) ? project : null;

    public static async Task<ManagerSyncEligibility> ReadAsync(DevCraftDbContext db, CancellationToken cancellationToken = default)
    {
        var projects = await db.Projects.AsNoTracking().Where(p => !p.SyncWithoutRemote).Select(p => new { p.Id, p.RemoteRepoUrl }).ToListAsync(cancellationToken);
        var excludedProjects = projects.Where(p => string.IsNullOrWhiteSpace(ManagerSyncContentRedactor.CleanUrl(p.RemoteRepoUrl))).Select(p => p.Id).ToHashSet();
        if (excludedProjects.Count == 0)
        {
            return None;
        }

        var excluded = new Dictionary<ManagerSyncRef, Guid>();
        foreach (var project in excludedProjects)
        {
            excluded[new ManagerSyncRef(ManagerSyncEntityType.Projects, project)] = project;
        }

        foreach (var repo in await db.Repos.AsNoTracking().Where(r => excludedProjects.Contains(r.ProjectId)).Select(r => new { r.Id, r.ProjectId }).ToListAsync(cancellationToken))
        {
            excluded[new ManagerSyncRef(ManagerSyncEntityType.Repos, repo.Id)] = repo.ProjectId;
        }

        var links = await db.WorkItemProjects.AsNoTracking().Select(l => new { l.Id, l.WorkItemId, l.ProjectId }).ToListAsync(cancellationToken);
        foreach (var link in links.Where(l => excludedProjects.Contains(l.ProjectId)))
        {
            excluded[new ManagerSyncRef(ManagerSyncEntityType.WorkItemProjects, link.Id)] = link.ProjectId;
        }

        var features = await db.Features.AsNoTracking().Select(f => new { f.Id, f.WorkItemId, f.ProjectId }).ToListAsync(cancellationToken);
        var excludedFeatures = new Dictionary<Guid, Guid>();
        foreach (var feature in features.Where(f => excludedProjects.Contains(f.ProjectId)))
        {
            excluded[new ManagerSyncRef(ManagerSyncEntityType.Features, feature.Id)] = feature.ProjectId;
            excludedFeatures[feature.Id] = feature.ProjectId;
        }

        if (excludedFeatures.Count > 0)
        {
            var ids = excludedFeatures.Keys.ToList();
            foreach (var doc in await db.FeatureDocs.AsNoTracking().Where(d => ids.Contains(d.FeatureId)).Select(d => new { d.Id, d.FeatureId }).ToListAsync(cancellationToken))
            {
                excluded[new ManagerSyncRef(ManagerSyncEntityType.FeatureDocs, doc.Id)] = excludedFeatures[doc.FeatureId];
            }

            foreach (var log in await db.FeatureLogs.AsNoTracking().Where(l => ids.Contains(l.FeatureId)).Select(l => new { l.Id, l.FeatureId }).ToListAsync(cancellationToken))
            {
                excluded[new ManagerSyncRef(ManagerSyncEntityType.FeatureLogs, log.Id)] = excludedFeatures[log.FeatureId];
            }
        }

        var eligibleFeatureItems = features.Where(f => !excludedProjects.Contains(f.ProjectId)).Select(f => f.WorkItemId).ToHashSet();
        foreach (var item in links.GroupBy(l => l.WorkItemId))
        {
            if (item.All(l => excludedProjects.Contains(l.ProjectId)) && !eligibleFeatureItems.Contains(item.Key))
            {
                excluded[new ManagerSyncRef(ManagerSyncEntityType.WorkItems, item.Key)] = item.Select(l => l.ProjectId).Order().First();
            }
        }

        return new ManagerSyncEligibility(excluded);
    }
}
