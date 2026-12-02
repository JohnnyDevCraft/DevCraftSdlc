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

        var holders = OccupiedBy(forWorkItemId);
        var groups = db.RepoGroups.Include(g => g.Repos).ThenInclude(r => r.Project)
            .Where(g => !g.ForPrs && (onlyGroupId == null || g.Id == onlyGroupId))
            .OrderBy(g => g.SortOrder).ThenBy(g => g.Name)
            .ToList();
        var names = db.Projects.Where(p => needed.Contains(p.Id)).ToDictionary(p => p.Id, p => p.Name);
        var blocks = new List<CopyBlock>();

        foreach (var group in groups)
        {
            var chosen = new Dictionary<Guid, Repo>();
            foreach (var projectId in needed)
            {
                var name = names.GetValueOrDefault(projectId, projectId.ToString());
                var copies = group.Repos.Where(r => r.ProjectId == projectId).ToList();
                if (copies.Count == 0)
                {
                    blocks.Add(new CopyBlock(projectId, name, group.Name, null, CopyBlockReason.NoCopyInGroup, $"Repo Group {group.Name} has no copy of {name}."));
                    continue;
                }

                foreach (var held in copies.Where(r => holders.ContainsKey(r.Id)))
                {
                    var path = WorkingCopyAllocator.PathOf(held);
                    blocks.Add(new CopyBlock(projectId, name, group.Name, path, CopyBlockReason.Occupied, $"{name} in {group.Name} ({path}) is held by {holders[held.Id]}."));
                }

                var repo = copies.FirstOrDefault(r => !holders.ContainsKey(r.Id));
                if (repo is null)
                {
                    continue;
                }

                var block = Check(repo, name, group.Name, report);
                if (block is null)
                {
                    chosen[projectId] = repo;
                }
                else
                {
                    blocks.Add(block);
                }
            }

            if (chosen.Count == needed.Count)
            {
                if (forWorkItemId is Guid found)
                {
                    report.WaitReasons.Remove(found);
                }

                return new GroupChoice(group, chosen);
            }
        }

        if (forWorkItemId is Guid waiting)
        {
            report.WaitReasons[waiting] = blocks;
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
            if (git.ResetToBase(path, target).Succeeded)
            {
                report.ResetCopies.Add(path);
            }
        }
    }

    /// <summary>
    /// Null when the copy can be used; otherwise why not (RG-14, AFC-5). Used by the allocator: a missing copy is cloned,
    /// and what it finds goes into the tick report.
    /// </summary>
    private CopyBlock? Check(Repo repo, string name, string groupName, TickReport report)
    {
        var path = WorkingCopyAllocator.PathOf(repo);
        var block = Evaluate(repo, name, groupName);
        switch (block?.Reason)
        {
            case CopyBlockReason.PathNotRooted:
                // A relative group path would resolve against the service's own folder; never clone or work there.
                AddOnce(report.Errors, $"Repo Group path for {path} is not a full path; set it in Repo Groups.");
                return block;
            case CopyBlockReason.Missing:
                try
                {
                    git.Clone(repo.Project.RemoteRepoUrl, path);
                    return null;
                }
                catch (Exception exception) when (exception is InvalidOperationException or IOException)
                {
                    AddOnce(report.Errors, $"Could not clone into {path}: {exception.Message}");
                    return new CopyBlock(repo.ProjectId, name, groupName, path, CopyBlockReason.CloneFailed,
                        $"{name} in {groupName} could not be cloned into {path}: {exception.Message}");
                }

            case CopyBlockReason.Dirty:
                AddOnce(report.DirtyCopies, path);
                return block;
            case CopyBlockReason.OffBaseBranch:
                AddOnce(report.OffBaseBranch, path);
                return block;
            default:
                return block;
        }
    }

    /// <summary>
    /// The side-effect-free availability check (D17): same reasons and messages as the allocator, but it never clones and
    /// writes nothing. Quarantine state is checked first, before any git call (Req 7).
    /// </summary>
    public CopyBlock? Evaluate(Repo repo, string name, string groupName)
    {
        var path = WorkingCopyAllocator.PathOf(repo);
        CopyBlock Block(CopyBlockReason reason, string message) => new(repo.ProjectId, name, groupName, path, reason, message);

        switch (repo.CleanupStatus)
        {
            case RepoCleanupStatus.Failed:
                return Block(CopyBlockReason.CleanupFailed, $"{name} in {groupName} ({path}) failed to return to its base branch: {repo.CleanupError}");
            case RepoCleanupStatus.Pending:
                return Block(CopyBlockReason.CleanupPending, $"{name} in {groupName} ({path}) is waiting to be returned to its base branch.");
        }

        if (!Path.IsPathRooted(path))
        {
            return Block(CopyBlockReason.PathNotRooted, $"Repo Group {groupName} has a path that is not a full path ({path}); set it in Repo Groups.");
        }

        if (!git.Exists(path))
        {
            return Block(CopyBlockReason.Missing, $"{name} in {groupName} ({path}) is missing; DevCraft clones it when work needs it.");
        }

        if (git.IsDirty(path))
        {
            return Block(CopyBlockReason.Dirty, $"{name} in {groupName} ({path}) has uncommitted changes.");
        }

        var current = git.CurrentBranch(path);
        var expected = BaseBranchFor(path);
        if (!string.Equals(current, expected, StringComparison.Ordinal))
        {
            return Block(CopyBlockReason.OffBaseBranch, $"{name} in {groupName} ({path}) is on {current ?? "a detached HEAD"}, not {expected}.");
        }

        return null;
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
    public HashSet<Guid> OccupiedRepoIds(Guid? exceptWorkItemId) => OccupiedBy(exceptWorkItemId).Keys.ToHashSet();

    /// <summary>
    /// The copies held by other Work Items, each with who holds it, for example "WI-2 CLI Logo (Implementation)", or
    /// "WI-2 (reads it)" for a Reference Only copy (AFC-6).
    /// </summary>
    public Dictionary<Guid, string> OccupiedBy(Guid? exceptWorkItemId)
    {
        var holders = new Dictionary<Guid, string>();
        var assigned = db.Features
            .Where(f => f.WorkItemId != exceptWorkItemId && f.RepoId != null
                        && f.Status != FeatureStatus.Complete && f.Status != FeatureStatus.Canceled)
            .Select(f => new { RepoId = f.RepoId!.Value, f.WorkItem.Number, f.Name, f.Status })
            .ToList();
        foreach (var feature in assigned)
        {
            holders.TryAdd(feature.RepoId, $"WI-{feature.Number} {feature.Name} ({feature.Status})");
        }

        foreach (var repoId in OccupiedRepoIdsCore(exceptWorkItemId).Where(id => !holders.ContainsKey(id)))
        {
            var number = ReaderOf(repoId, exceptWorkItemId);
            holders[repoId] = number is null ? "another Work Item" : $"WI-{number} (reads it)";
        }

        return holders;
    }

    private int? ReaderOf(Guid repoId, Guid? exceptWorkItemId)
    {
        var repo = db.Repos.Single(r => r.Id == repoId);
        return db.WorkItemProjects
            .Where(p => p.ProjectId == repo.ProjectId && !p.Writes && p.WorkItemId != exceptWorkItemId)
            .Where(p => db.Features.Any(f => f.WorkItemId == p.WorkItemId && f.Repo!.RepoGroupId == repo.RepoGroupId
                                             && f.Status != FeatureStatus.Complete && f.Status != FeatureStatus.Canceled))
            .Select(p => (int?)p.WorkItem.Number)
            .FirstOrDefault();
    }

    private HashSet<Guid> OccupiedRepoIdsCore(Guid? exceptWorkItemId)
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
