using DevCraft.Core.Data;
using DevCraft.Core.Domain;

namespace DevCraft.Core.Workflow;

/// <summary>
/// The one place Work Item and Project links are created and their removal is remembered (WI-151 R14). A link for a pair
/// that was removed before gets its old ID back, so Manager, which keeps the pair unique including deleted rows, sees the
/// same record come back instead of a duplicate. Only the historical schema data step in <c>UpgradeData</c> creates links
/// without it.
/// </summary>
public static class WorkItemProjectLinkFactory
{
    /// <summary>A new, unsaved link for the pair; the caller adds it. Reuses and forgets a remembered ID.</summary>
    public static WorkItemProject Create(DevCraftDbContext db, Guid workItemId, Guid projectId, bool writes, ProjectLinkSource addedBy = ProjectLinkSource.Operator)
    {
        var link = new WorkItemProject { WorkItemId = workItemId, ProjectId = projectId, Writes = writes, AddedBy = addedBy };
        if (Remembered(db, workItemId, projectId) is { } removed)
        {
            link.Id = removed.LinkId;
            db.RemovedWorkItemProjectLinks.Remove(removed);
        }

        return link;
    }

    /// <summary>Removes <paramref name="link"/> and remembers its ID for the pair, replacing any older memory.</summary>
    public static void Remove(DevCraftDbContext db, WorkItemProject link, DateTime removedAt)
    {
        if (Remembered(db, link.WorkItemId, link.ProjectId) is { } older)
        {
            db.RemovedWorkItemProjectLinks.Remove(older);
        }

        db.WorkItemProjects.Remove(link);
        db.RemovedWorkItemProjectLinks.Add(new RemovedWorkItemProjectLink
        {
            LinkId = link.Id,
            WorkItemId = link.WorkItemId,
            ProjectId = link.ProjectId,
            RemovedAt = removedAt,
        });
    }

    private static RemovedWorkItemProjectLink? Remembered(DevCraftDbContext db, Guid workItemId, Guid projectId) =>
        db.RemovedWorkItemProjectLinks.Local.FirstOrDefault(r => r.WorkItemId == workItemId && r.ProjectId == projectId
                                                                 && db.Entry(r).State != Microsoft.EntityFrameworkCore.EntityState.Deleted)
        ?? db.RemovedWorkItemProjectLinks.FirstOrDefault(r => r.WorkItemId == workItemId && r.ProjectId == projectId);
}
