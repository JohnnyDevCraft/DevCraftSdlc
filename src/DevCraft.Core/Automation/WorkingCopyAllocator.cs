using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using DevCraft.Core.Workflow;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Core.Automation;

/// <summary>
/// Assigns working copies per Work Item (RG-6, RG-7, RG-8, RG-13, RG-14): the first non-review group, in the operator's
/// order, where every repository the Work Item writes or reads has a free, clean copy.
/// </summary>
public sealed class WorkingCopyAllocator(DevCraftDbContext db, IGitInspector git)
{
    public static string PathOf(Repo repo) => Path.Combine(repo.RepoGroup?.Path ?? "", repo.FolderName);

    public void Allocate(TickReport report)
    {
        var waiting = db.Features
            .Where(f => f.RepoId == null && f.Status != FeatureStatus.Complete && f.Status != FeatureStatus.Canceled)
            .Select(f => f.WorkItemId)
            .Distinct()
            .ToList();
        if (waiting.Count == 0)
        {
            return;
        }

        var groups = db.RepoGroups.Include(g => g.Repos).ThenInclude(r => r.Project)
            .Where(g => !g.ForPrs)
            .OrderBy(g => g.SortOrder).ThenBy(g => g.Name)
            .ToList();

        foreach (var workItemId in waiting)
        {
            AllocateWorkItem(workItemId, groups, report);
        }
    }

    private void AllocateWorkItem(Guid workItemId, List<RepoGroup> groups, TickReport report)
    {
        var features = db.Features.Where(f => f.WorkItemId == workItemId).ToList()
            .Where(f => FeatureLifecycle.IsOpen(f.Status)).ToList();
        var unassigned = features.Where(f => f.RepoId == null).ToList();
        var written = unassigned.Select(f => f.ProjectId).Distinct().ToList();
        var read = db.WorkItemProjects.Where(p => p.WorkItemId == workItemId && !p.Writes).Select(p => p.ProjectId).ToList()
            .Except(written).ToList();
        var occupied = OccupiedRepoIds(workItemId);

        // Features of a Work Item already placed stay in that group.
        var placedGroup = features.Where(f => f.RepoId != null)
            .Select(f => db.Repos.Where(r => r.Id == f.RepoId).Select(r => r.RepoGroupId).FirstOrDefault())
            .FirstOrDefault(id => id != null);
        var candidates = placedGroup is null ? groups : groups.Where(g => g.Id == placedGroup).ToList();

        foreach (var group in candidates)
        {
            var chosen = new Dictionary<Guid, Repo>();
            var ok = true;
            foreach (var projectId in written.Concat(read))
            {
                var repo = group.Repos.FirstOrDefault(r => r.ProjectId == projectId && !occupied.Contains(r.Id));
                if (repo is null)
                {
                    ok = false;
                    break;
                }

                var path = PathOf(repo);
                if (!git.Exists(path))
                {
                    git.Clone(repo.Project.RemoteRepoUrl, path);
                }
                else if (git.IsDirty(path))
                {
                    if (!report.DirtyCopies.Contains(path))
                    {
                        report.DirtyCopies.Add(path);
                    }

                    ok = false;
                    break;
                }

                chosen[projectId] = repo;
            }

            if (!ok)
            {
                continue;
            }

            foreach (var feature in unassigned)
            {
                feature.RepoId = chosen[feature.ProjectId].Id;
            }

            db.SaveChanges();
            return;
        }

        report.WaitingForCopy.AddRange(unassigned.Select(f => f.Id));
    }

    /// <summary>
    /// Copies in use by other Work Items: written by an open Feature, or read by a Work Item whose open Features are in
    /// the same group.
    /// </summary>
    private HashSet<Guid> OccupiedRepoIds(Guid exceptWorkItemId)
    {
        var openAssigned = db.Features
            .Where(f => f.WorkItemId != exceptWorkItemId && f.RepoId != null
                        && f.Status != FeatureStatus.Complete && f.Status != FeatureStatus.Canceled)
            .Select(f => new { f.WorkItemId, RepoId = f.RepoId!.Value })
            .ToList();
        var occupied = openAssigned.Select(a => a.RepoId).ToHashSet();

        foreach (var workItem in openAssigned.GroupBy(a => a.WorkItemId))
        {
            var groupIds = db.Repos.Where(r => workItem.Select(a => a.RepoId).Contains(r.Id)).Select(r => r.RepoGroupId).Distinct().ToList();
            var readProjects = db.WorkItemProjects.Where(p => p.WorkItemId == workItem.Key && !p.Writes).Select(p => p.ProjectId).ToList();
            foreach (var repoId in db.Repos.Where(r => groupIds.Contains(r.RepoGroupId) && readProjects.Contains(r.ProjectId)).Select(r => r.Id))
            {
                occupied.Add(repoId);
            }
        }

        return occupied;
    }
}
