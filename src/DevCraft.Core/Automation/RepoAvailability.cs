using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using DevCraft.Core.Workflow;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Core.Automation;

public sealed record GroupChoice(RepoGroup Group, IReadOnlyDictionary<Guid, Repo> Repos);

/// <summary>
/// Decides which Repo Group a Work Item can use (RG-16): for every repository it writes or reads, the group must have a
/// copy that no other Work Item holds, that is on the base branch and whose working tree is clean. Repositories the
/// Work Item does not use may be busy. Also returns released copies to the base branch (RG-17).
/// </summary>
public sealed class RepoAvailability(DevCraftDbContext db, IGitInspector git, string configuredBaseBranch)
{
    public string BaseBranchFor(string path) =>
        string.IsNullOrWhiteSpace(configuredBaseBranch) ? git.DefaultBranch(path) : configuredBaseBranch;

    public GroupChoice? FindGroup(
        IReadOnlyCollection<Guid> writtenProjects,
        IReadOnlyCollection<Guid> readProjects,
        TickReport report,
        Guid? forWorkItemId = null,
        Guid? onlyGroupId = null)
    {
        var needed = writtenProjects.Concat(readProjects).Distinct().ToList();
        if (needed.Count == 0)
        {
            return null;
        }

        var occupied = OccupiedRepoIds(forWorkItemId);
        var groups = db.RepoGroups.Include(g => g.Repos).ThenInclude(r => r.Project)
            .Where(g => !g.ForPrs && (onlyGroupId == null || g.Id == onlyGroupId))
            .OrderBy(g => g.SortOrder).ThenBy(g => g.Name)
            .ToList();

        foreach (var group in groups)
        {
            var chosen = new Dictionary<Guid, Repo>();
            foreach (var projectId in needed)
            {
                var repo = group.Repos.FirstOrDefault(r => r.ProjectId == projectId && !occupied.Contains(r.Id));
                if (repo is null || !Usable(repo, report))
                {
                    chosen.Clear();
                    break;
                }

                chosen[projectId] = repo;
            }

            if (chosen.Count == needed.Count)
            {
                return new GroupChoice(group, chosen);
            }
        }

        return null;
    }

    /// <summary>
    /// A copy whose last Feature is Complete or Canceled and that is still on that Feature's branch with a clean tree is
    /// switched back to the base branch. Copies on any other branch, or with changes, are left for the operator.
    /// </summary>
    public void ResetReleasedCopies(TickReport report)
    {
        var occupied = OccupiedRepoIds(null);
        var lastFeatures = db.Features.Include(f => f.Repo).ThenInclude(r => r!.RepoGroup)
            .Where(f => f.RepoId != null && f.Branch != null)
            .AsEnumerable()
            .GroupBy(f => f.RepoId!.Value)
            .Select(g => g.OrderByDescending(f => f.StatusChangedAt).First())
            .Where(f => !FeatureLifecycle.IsOpen(f.Status) && !occupied.Contains(f.RepoId!.Value))
            .ToList();

        foreach (var feature in lastFeatures)
        {
            var path = WorkingCopyAllocator.PathOf(feature.Repo!);
            if (!git.Exists(path) || git.CurrentBranch(path) != feature.Branch || git.IsDirty(path))
            {
                continue;
            }

            var target = BaseBranchFor(path);
            if (git.Checkout(path, target))
            {
                report.ResetCopies.Add(path);
            }
        }
    }

    private bool Usable(Repo repo, TickReport report)
    {
        var path = WorkingCopyAllocator.PathOf(repo);
        if (!Path.IsPathRooted(path))
        {
            // A relative group path would resolve against the service's own folder; never clone or work there.
            AddOnce(report.Errors, $"Repo Group path for {path} is not a full path; set it in Repo Groups.");
            return false;
        }

        if (!git.Exists(path))
        {
            try
            {
                git.Clone(repo.Project.RemoteRepoUrl, path);
                return true;
            }
            catch (Exception exception) when (exception is InvalidOperationException or IOException)
            {
                AddOnce(report.Errors, $"Could not clone into {path}: {exception.Message}");
                return false;
            }
        }

        if (git.IsDirty(path))
        {
            AddOnce(report.DirtyCopies, path);
            return false;
        }

        if (!string.Equals(git.CurrentBranch(path), BaseBranchFor(path), StringComparison.Ordinal))
        {
            AddOnce(report.OffBaseBranch, path);
            return false;
        }

        return true;
    }

    private static void AddOnce(List<string> list, string value)
    {
        if (!list.Contains(value))
        {
            list.Add(value);
        }
    }

    /// <summary>
    /// Copies held by other Work Items: assigned to an open Feature, or read by a Work Item whose open Features are in the
    /// same group.
    /// </summary>
    public HashSet<Guid> OccupiedRepoIds(Guid? exceptWorkItemId)
    {
        var openAssigned = db.Features
            .Where(f => f.WorkItemId != exceptWorkItemId && f.RepoId != null
                        && f.Status != FeatureStatus.Complete && f.Status != FeatureStatus.Canceled)
            .Select(f => new { f.WorkItemId, RepoId = f.RepoId!.Value })
            .ToList();
        var occupied = openAssigned.Select(a => a.RepoId).ToHashSet();

        foreach (var workItem in openAssigned.GroupBy(a => a.WorkItemId))
        {
            var repoIds = workItem.Select(a => a.RepoId).ToList();
            var groupIds = db.Repos.Where(r => repoIds.Contains(r.Id)).Select(r => r.RepoGroupId).Distinct().ToList();
            var readProjects = db.WorkItemProjects.Where(p => p.WorkItemId == workItem.Key && !p.Writes).Select(p => p.ProjectId).ToList();
            foreach (var repoId in db.Repos.Where(r => groupIds.Contains(r.RepoGroupId) && readProjects.Contains(r.ProjectId)).Select(r => r.Id))
            {
                occupied.Add(repoId);
            }
        }

        return occupied;
    }
}
