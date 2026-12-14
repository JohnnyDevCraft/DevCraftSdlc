using DevCraft.Core.Data;
using DevCraft.Core.Domain.ManagerSync;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Core.ManagerSync;

/// <summary>
/// The synced records of one Project: the Project, its Repos, Work Item links, Features and their documents and logs
/// (WI-151 R10, R11). Work Items and Repo Groups are not under a single Project and are not included.
/// </summary>
internal static class ManagerSyncProjectScope
{
    public static async Task<HashSet<ManagerSyncRef>> RefsAsync(DevCraftDbContext db, Guid projectId, CancellationToken cancellationToken)
    {
        var features = await db.Features.Where(f => f.ProjectId == projectId).Select(f => f.Id).ToListAsync(cancellationToken);
        var refs = new HashSet<ManagerSyncRef> { new(ManagerSyncEntityType.Projects, projectId) };
        Add(refs, ManagerSyncEntityType.Repos, await db.Repos.Where(r => r.ProjectId == projectId).Select(r => r.Id).ToListAsync(cancellationToken));
        Add(refs, ManagerSyncEntityType.WorkItemProjects, await db.WorkItemProjects.Where(l => l.ProjectId == projectId).Select(l => l.Id).ToListAsync(cancellationToken));
        Add(refs, ManagerSyncEntityType.Features, features);
        Add(refs, ManagerSyncEntityType.FeatureDocs, await db.FeatureDocs.Where(d => features.Contains(d.FeatureId)).Select(d => d.Id).ToListAsync(cancellationToken));
        Add(refs, ManagerSyncEntityType.FeatureLogs, await db.FeatureLogs.Where(l => features.Contains(l.FeatureId)).Select(l => l.Id).ToListAsync(cancellationToken));
        return refs;
    }

    private static void Add(HashSet<ManagerSyncRef> refs, ManagerSyncEntityType type, IEnumerable<Guid> ids)
    {
        foreach (var id in ids)
        {
            refs.Add(new ManagerSyncRef(type, id));
        }
    }
}
