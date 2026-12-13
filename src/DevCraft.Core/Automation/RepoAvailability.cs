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
public sealed class RepoAvailability(DevCraftDbContext db, IGitInspector git, string configuredBaseBranch, IClock? clock = null, ReviewFolders? reviewFolders = null)
{
    private readonly IClock _clock = clock ?? SystemClock.Instance;

    public string BaseBranchFor(string path) =>
        string.IsNullOrWhiteSpace(configuredBaseBranch) ? git.DefaultBranch(path) : configuredBaseBranch;

    /// <summary>
    /// True when the group is locked now, read from the database without tracking (WI-143 D9): the allocators call it
    /// just before saving an assignment, so a lock committed while <see cref="FindGroup"/> was checking copies wins.
    /// </summary>
    public bool IsLockedNow(Guid groupId) =>
        db.RepoGroups.AsNoTracking().Where(g => g.Id == groupId).Select(g => g.IsLocked).FirstOrDefault();

    /// <summary>Records that the chosen group was locked before the assignment could be saved.</summary>
    public static void WaitForLockedGroup(TickReport report, Guid workItemId, GroupChoice choice)
    {
        var (projectId, repo) = choice.Repos.First();
        var reasons = report.WaitReasons.TryGetValue(workItemId, out var existing) ? existing : report.WaitReasons[workItemId] = [];
        reasons.Add(new CopyBlock(projectId, repo.Project?.Name ?? projectId.ToString(), choice.Group.Name, null,
            CopyBlockReason.GroupLocked, RepoGroupLock.LockedMessage(choice.Group.Name)));
    }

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
            // The manual hold (WI-143 R4.5): the only place a group is chosen, so every allocation path inherits it.
            if (group.IsLocked)
            {
                var first = needed[0];
                blocks.Add(new CopyBlock(first, names.GetValueOrDefault(first, first.ToString()), group.Name, null,
                    CopyBlockReason.GroupLocked, RepoGroupLock.LockedMessage(group.Name)));
                continue;
            }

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
    /// Recycles working copies through the verified reset (Spec C, Req 10-12). Copies marked Pending, and Failed copies past
    /// the retry backoff, are reset when no Work Item holds them; on success the state is cleared, otherwise the copy stays
    /// Failed with a recovery step. Copies from before cleanup state existed (legacy) are still returned to the base branch
    /// when their last Feature is closed and they are clean on that Feature's branch.
    /// </summary>
    public void ResetReleasedCopies(TickReport report)
    {
        var occupied = OccupiedRepoIds(null);
        var now = _clock.UtcNow;
        var marked = db.Repos.Include(r => r.RepoGroup)
            .Where(r => r.CleanupStatus != RepoCleanupStatus.None)
            .ToList();
        // A locked group's copies wait (WI-143 D12): they stay marked and recycle on the first tick after unlock.
        foreach (var repo in marked.Where(r => r.RepoGroup?.IsLocked != true && !occupied.Contains(r.Id) && RepoCleanup.BackoffElapsed(r, now)))
        {
            Recycle(repo, report);
        }

        db.SaveChanges();

        var lastFeatures = db.Features.Include(f => f.Repo).ThenInclude(r => r!.RepoGroup)
            .Where(f => f.RepoId != null && f.Branch != null)
            .AsEnumerable()
            .GroupBy(f => f.RepoId!.Value)
            .Select(g => g.OrderByDescending(f => f.StatusChangedAt).First())
            .Where(f => !FeatureLifecycle.IsOpen(f.Status) && !occupied.Contains(f.RepoId!.Value) && f.Repo!.RepoGroup?.IsLocked != true
                        && f.Repo!.CleanupStatus == RepoCleanupStatus.None && !marked.Contains(f.Repo))
            .ToList();

        foreach (var feature in lastFeatures)
        {
            var path = WorkingCopyAllocator.PathOf(feature.Repo!);
            if (!git.Exists(path) || git.CurrentBranch(path) != feature.Branch || git.IsDirty(path))
            {
                continue;
            }

            var target = BaseBranchFor(path);
            var result = git.ResetToBase(path, target);
            if (result.Succeeded)
            {
                report.ResetCopies.Add(path);
            }
            else
            {
                // Keep the Feature so the retry knows this copy may still be on the Feature's branch.
                feature.Repo!.CleanupFeatureId = feature.Id;
                Fail(feature.Repo!, path, RecoveryFor(result, target, path), report);
            }
        }

        db.SaveChanges();
    }

    /// <summary>
    /// The verified recycle of one copy, without the holder or backoff checks (callers do those). Refuses, non-destructively,
    /// a missing copy, a copy on an unexpected branch, a dirty tree and Feature commits on no remote; otherwise runs
    /// <see cref="IGitInspector.ResetToBase"/>. The caller saves. True when the copy is verified on its base branch.
    /// </summary>
    public bool Recycle(Repo repo, TickReport report)
    {
        var path = WorkingCopyAllocator.PathOf(repo);
        if (!git.Exists(path))
        {
            Fail(repo, path, $"{path} is missing; restore the folder or Rescan the Repo Group, then Retry.", report);
            return false;
        }

        var target = BaseBranchFor(path);
        var expected = repo.CleanupFeatureId is Guid featureId
            ? db.Features.Where(f => f.Id == featureId).Select(f => f.Branch).FirstOrDefault()
            : null;
        var current = git.CurrentBranch(path);
        if (current != target && (expected is null || current != expected))
        {
            Fail(repo, path, $"The copy {path} is on {current ?? "a detached HEAD"}; switch it to {target} or commit and push, then Retry.", report);
            return false;
        }

        if (git.IsDirty(path))
        {
            Fail(repo, path, $"{path} has uncommitted changes; commit or stash changes in {path}, then Retry.", report);
            return false;
        }

        // A repository with no remote keeps its commits on the named branch, in the same repository; switching to the base
        // leaves that branch in place (ResetToBase never deletes a branch), so there is nothing to push first (WI-143 R7.4,
        // R10.8). A Git error reading the remotes is never "no remote" (PR #16 review S2).
        var remotes = current != target ? git.Remotes(path) : null;
        if (remotes is { Ok: false })
        {
            Fail(repo, path, $"DevCraft could not read the repository's remotes in {path}, so the copy was not reset. {remotes.Error} Fix the repository, then Retry.", report);
            return false;
        }

        if (remotes is { LocalOnly: false } && git.UnpushedCount(path) is var unpushed and > 0)
        {
            Fail(repo, path, $"Branch {current} in {path} has {unpushed} commit(s) on no remote; push it or use Make safe and release, then Retry.", report);
            return false;
        }

        var result = git.ResetToBase(path, target);
        if (!result.Succeeded)
        {
            Fail(repo, path, RecoveryFor(result, target, path), report);
            return false;
        }

        if (repo.CleanupStatus == RepoCleanupStatus.Failed)
        {
            report.RecoveredCopies.Add(path);
        }

        RepoCleanup.Clear(repo);
        report.ResetCopies.Add(path);
        return true;
    }

    /// <summary>What went wrong, said so the operator knows the next step (Req 11, 19).</summary>
    public static string RecoveryFor(GitSyncResult result, string target, string path) => result.Outcome switch
    {
        GitSyncOutcome.NoUpstream =>
            $"{target} in {path} has no upstream branch; run git branch --set-upstream-to=origin/{target} {target} there, then Retry.",
        GitSyncOutcome.Diverged =>
            $"{target} in {path} has commits that are not on its upstream; push them or reconcile the branch, then Retry. {result.Output}".TrimEnd(),
        GitSyncOutcome.PullFailed =>
            $"git pull --ff-only failed in {path}: {result.Output} Check the network and Git credentials, then Retry.",
        GitSyncOutcome.CheckoutFailed => $"git checkout {target} failed in {path}: {result.Output}",
        GitSyncOutcome.Dirty => $"{path} has uncommitted changes; commit or stash changes in {path}, then Retry.",
        GitSyncOutcome.Missing => $"{path} is missing; restore the folder or Rescan the Repo Group, then Retry.",
        _ => result.Output,
    };

    private void Fail(Repo repo, string path, string reason, TickReport report)
    {
        var changed = repo.CleanupStatus != RepoCleanupStatus.Failed;
        RepoCleanup.MarkFailed(repo, reason, _clock.UtcNow);
        report.CleanupFailures.Add(new CleanupFailure(path, reason, changed));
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
    /// same group. Review holders do not count (D16).
    /// </summary>
    public HashSet<Guid> OccupiedRepoIds(Guid? exceptWorkItemId) => OccupiedBy(exceptWorkItemId).Keys.ToHashSet();

    /// <summary>
    /// The copies held by other Work Items, each with who holds it, for example "WI-2 CLI Logo (Implementation)", or
    /// "WI-2 (reads it)" for a Reference Only copy (AFC-6). Built on <see cref="Holders"/>, so views and the allocator agree.
    /// </summary>
    public Dictionary<Guid, string> OccupiedBy(Guid? exceptWorkItemId)
    {
        var holders = new Dictionary<Guid, string>();
        var all = Holders(exceptWorkItemId);
        foreach (var writer in all.Where(h => h.Kind == CopyHolderKind.Writes))
        {
            holders.TryAdd(writer.RepoId, $"WI-{writer.Number} {writer.FeatureName} ({writer.Status})");
        }

        foreach (var reader in all.Where(h => h.Kind == CopyHolderKind.ReadOnly))
        {
            holders.TryAdd(reader.RepoId, $"WI-{reader.Number} (reads it)");
        }

        return holders;
    }

    /// <summary>
    /// Every holder of every copy (D12): open Features assigned to a copy (writers), every Work Item that reads a Project
    /// with open Features in the copy's group (Reference Only), and open review runs working in a copy's folder (D16).
    /// </summary>
    public List<CopyHolder> Holders(Guid? exceptWorkItemId)
    {
        var openRuns = db.AgentRuns.Where(r => r.EndedAt == null && r.FeatureId != null)
            .Select(r => new { r.Id, FeatureId = r.FeatureId!.Value, r.Kind, r.WorkingDirectory, r.StartedAt })
            .ToList();
        var assigned = db.Features
            .Where(f => f.WorkItemId != exceptWorkItemId && f.RepoId != null
                        && f.Status != FeatureStatus.Complete && f.Status != FeatureStatus.Canceled)
            .OrderBy(f => f.StartDate)
            .Select(f => new
            {
                f.Id, RepoId = f.RepoId!.Value, f.WorkItemId, f.WorkItem.Number, Title = f.WorkItem.Name, f.Name, f.Status, f.Branch, f.IsActive,
            })
            .ToList();
        var holders = new List<CopyHolder>();
        foreach (var feature in assigned)
        {
            var run = openRuns.Where(r => r.FeatureId == feature.Id && r.Kind != AgentRunKind.Review)
                .OrderByDescending(r => r.StartedAt).FirstOrDefault();
            holders.Add(new CopyHolder(feature.RepoId, CopyHolderKind.Writes, feature.WorkItemId, feature.Number, feature.Title, feature.Id,
                feature.Name, feature.Status, feature.Branch, feature.IsActive || run is not null, run?.Id));
        }

        foreach (var workItem in assigned.GroupBy(a => a.WorkItemId))
        {
            var repoIds = workItem.Select(a => a.RepoId).ToList();
            var groupIds = db.Repos.Where(r => repoIds.Contains(r.Id)).Select(r => r.RepoGroupId).Distinct().ToList();
            var readProjects = db.WorkItemProjects.Where(p => p.WorkItemId == workItem.Key && !p.Writes).Select(p => p.ProjectId).ToList();
            var first = workItem.First();
            var active = workItem.Any(a => a.IsActive || openRuns.Any(r => r.FeatureId == a.Id && r.Kind != AgentRunKind.Review));
            foreach (var repoId in db.Repos.Where(r => groupIds.Contains(r.RepoGroupId) && readProjects.Contains(r.ProjectId)).Select(r => r.Id).ToList())
            {
                holders.Add(new CopyHolder(repoId, CopyHolderKind.ReadOnly, workItem.Key, first.Number, first.Title, null, null, null, null, active, null));
            }
        }

        var reviews = openRuns.Where(r => r.Kind == AgentRunKind.Review && !string.IsNullOrWhiteSpace(r.WorkingDirectory)).ToList();
        if (reviews.Count > 0)
        {
            var repos = db.Repos.Include(r => r.RepoGroup).ToList();
            var reviewed = reviews.Select(r => r.FeatureId).Distinct().ToList();
            var features = db.Features.Where(f => reviewed.Contains(f.Id) && f.WorkItemId != exceptWorkItemId)
                .Select(f => new { f.Id, f.WorkItemId, f.WorkItem.Number, Title = f.WorkItem.Name, f.Name, f.Status, f.Branch })
                .ToDictionary(f => f.Id);
            foreach (var review in reviews)
            {
                var repo = repos.FirstOrDefault(r => SamePath(WorkingCopyAllocator.PathOf(r), review.WorkingDirectory!));
                if (repo is null || !features.TryGetValue(review.FeatureId, out var feature))
                {
                    continue;
                }

                holders.Add(new CopyHolder(repo.Id, CopyHolderKind.Review, feature.WorkItemId, feature.Number, feature.Title, feature.Id,
                    feature.Name, feature.Status, feature.Branch, true, review.Id));
            }
        }

        // A copy being prepared for a review, or between two reviews, has no open run yet (WI-145 R12).
        foreach (var folder in reviewFolders?.All().Where(f => !holders.Any(h => h.RepoId == f.RepoId && h.FeatureId == f.FeatureId)).ToList() ?? [])
        {
            var feature = db.Features.Where(f => f.Id == folder.FeatureId && f.WorkItemId != exceptWorkItemId)
                .Select(f => new { f.Id, f.WorkItemId, f.WorkItem.Number, Title = f.WorkItem.Name, f.Name, f.Status, f.Branch })
                .FirstOrDefault();
            if (feature is not null)
            {
                holders.Add(new CopyHolder(folder.RepoId, CopyHolderKind.Review, feature.WorkItemId, feature.Number, feature.Title, feature.Id,
                    feature.Name, feature.Status, feature.Branch, true, null));
            }
        }

        return holders;
    }

    private static bool SamePath(string a, string b)
    {
        static string Normalize(string path) => Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        return string.Equals(Normalize(a), Normalize(b), comparison);
    }
}
