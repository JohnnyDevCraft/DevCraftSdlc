using DevCraft.Core.Data;
using DevCraft.Core.Domain.ManagerSync;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Core.ManagerSync;

/// <summary>
/// The Project each local record belongs to, for the held list and completeness (WI-151 TASK-102, TASK-103). Repo Groups
/// and Work Items have no single Project and map to null, as do records already deleted here.
/// </summary>
public static class ManagerRecordProjects
{
    public static async Task<Dictionary<Guid, Guid?>> ReadAsync(
        DevCraftDbContext db, ManagerSyncEntityType type, IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken = default)
    {
        if (ids.Count == 0)
        {
            return [];
        }

        var pairs = type switch
        {
            ManagerSyncEntityType.Projects => await db.Projects.Where(p => ids.Contains(p.Id)).Select(p => new { p.Id, ProjectId = (Guid?)p.Id }).ToListAsync(cancellationToken),
            ManagerSyncEntityType.Repos => await db.Repos.Where(r => ids.Contains(r.Id)).Select(r => new { r.Id, ProjectId = (Guid?)r.ProjectId }).ToListAsync(cancellationToken),
            ManagerSyncEntityType.WorkItemProjects => await db.WorkItemProjects.Where(l => ids.Contains(l.Id)).Select(l => new { l.Id, ProjectId = (Guid?)l.ProjectId }).ToListAsync(cancellationToken),
            ManagerSyncEntityType.Features => await db.Features.Where(f => ids.Contains(f.Id)).Select(f => new { f.Id, ProjectId = (Guid?)f.ProjectId }).ToListAsync(cancellationToken),
            ManagerSyncEntityType.FeatureDocs => await db.FeatureDocs.Where(d => ids.Contains(d.Id)).Select(d => new { d.Id, ProjectId = (Guid?)d.Feature.ProjectId }).ToListAsync(cancellationToken),
            ManagerSyncEntityType.FeatureLogs => await db.FeatureLogs.Where(l => ids.Contains(l.Id)).Select(l => new { l.Id, ProjectId = (Guid?)l.Feature.ProjectId }).ToListAsync(cancellationToken),
            _ => [],
        };

        return pairs.ToDictionary(p => p.Id, p => p.ProjectId);
    }

    public static async Task<Dictionary<Guid, string>> NamesAsync(DevCraftDbContext db, IReadOnlyCollection<Guid> projectIds, CancellationToken cancellationToken = default) =>
        projectIds.Count == 0
            ? []
            : await db.Projects.Where(p => projectIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.Name, cancellationToken);
}
