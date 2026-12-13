using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using DevCraft.Core.Workflow;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Core.Automation;

/// <summary>
/// The operator's Reset Repository and Retry cleanup for one working copy (Spec D, Req 15-20). Callers run it under the
/// tick gate so it never races the allocator. Nothing destructive: a copy with uncommitted or unpushed work is refused,
/// (commits on the base branch itself are safe: the verified reset reports them as Diverged and changes nothing),
/// and the switch to the base branch goes only through <see cref="IGitInspector.ResetToBase"/>. Interrupted Features are
/// released and Blocked, keeping their branch, pull request, documents and log, until the operator unblocks them.
/// </summary>
public sealed class WorkingCopyReset(DevCraftDbContext db, IGitInspector git, string baseBranch, IClock clock, Action<Guid> stopRuns,
    ReviewFolders? reviewFolders = null)
{
    private readonly RepoAvailability _availability = new(db, git, baseBranch, clock, reviewFolders);
    private readonly FeatureWorkflow _features = new(db, clock);

    /// <summary>Cleanup failures and recoveries from the last command, for the same service-log lines a tick writes (Req 13).</summary>
    public TickReport Report { get; } = new();

    /// <summary>True when the last command changed state (runs, Features or cleanup state); a refusal changes nothing.</summary>
    public bool Changed { get; private set; }

    /// <summary>Read-only: never clones, fetches or changes anything (D17).</summary>
    public RepoResetPreview? Preview(Guid repoId)
    {
        var repo = Load(repoId);
        return repo is null ? null : Build(repo);
    }

    /// <param name="expectedFeatureIds">
    /// The holding Features the operator saw in the preview. When given and the Features holding the copy now differ, the
    /// reset is not run and the operator is asked to confirm again with the current effects.
    /// </param>
    public WorkflowResult Reset(Guid repoId, bool confirmed, IReadOnlyCollection<Guid>? expectedFeatureIds = null)
    {
        var repo = Load(repoId);
        if (repo is null)
        {
            return WorkflowResult.Fail("Repo not found.");
        }

        var preview = Build(repo);
        if (preview.Blockers.Count > 0)
        {
            return WorkflowResult.Fail("Reset Repository is not possible: " + string.Join(" ", preview.Blockers));
        }

        var effects = preview.Effects.Count == 0 ? "No Feature holds it." : string.Join(" ", preview.Effects);
        if (!confirmed)
        {
            return WorkflowResult.NeedsConfirmation($"Reset {preview.Path} to {preview.BaseBranch}? {effects}");
        }

        var path = preview.Path;
        var writers = preview.Holders.Where(h => h.Kind == CopyHolderKind.Writes && h.FeatureId is not null).ToList();
        if (expectedFeatureIds is not null && !writers.Select(w => w.FeatureId!.Value).ToHashSet().SetEquals(expectedFeatureIds))
        {
            return WorkflowResult.NeedsConfirmation(
                $"The Features holding {path} changed since the preview. Reset {path} to {preview.BaseBranch}? {effects}");
        }

        var wasFailed = repo.CleanupStatus == RepoCleanupStatus.Failed;
        Changed = true;
        foreach (var writer in writers.Where(w => w.IsActive))
        {
            stopRuns(writer.FeatureId!.Value);
        }

        var dirty = git.IsDirty(path);
        // A local-only copy's commits stay on its branch in the same repository; nothing is "on no remote" (WI-143 R7.4).
        // A Git error reading the remotes is never "no remote" (PR #16 review S2).
        var offBase = git.CurrentBranch(path) != preview.BaseBranch;
        var remotes = offBase ? git.Remotes(path) : null;
        var unpushed = remotes is { Ok: true, LocalOnly: false } ? git.UnpushedCount(path) : 0;
        if (dirty || unpushed > 0 || remotes is { Ok: false })
        {
            var left = dirty ? "uncommitted changes" : unpushed > 0 ? $"{unpushed} commit(s) on no remote" : null;
            var message = left is null
                ? $"DevCraft could not read the repository's remotes in {path}, so it was not reset. {remotes!.Error} Fix the repository, then Reset again."
                : $"The stopped agent left {left} in {path}; use Make safe and release or commit and push, then Reset again.";
            foreach (var writer in writers)
            {
                Hold(writer.FeatureId!.Value, message, release: false);
            }

            RepoCleanup.MarkFailed(repo, message, clock.UtcNow);
            Report.CleanupFailures.Add(new CleanupFailure(path, message, !wasFailed));
            db.SaveChanges();
            return WorkflowResult.Fail(message);
        }

        foreach (var writer in writers)
        {
            Hold(writer.FeatureId!.Value, $"Working copy {path} was reset by the operator; Unblock to resume.", release: true);
        }

        RepoCleanup.MarkPending(repo, null, clock.UtcNow);
        db.SaveChanges();
        var result = git.ResetToBase(path, preview.BaseBranch);
        if (!result.Succeeded)
        {
            var reason = RepoAvailability.RecoveryFor(result, preview.BaseBranch, path);
            RepoCleanup.MarkFailed(repo, reason, clock.UtcNow);
            Report.CleanupFailures.Add(new CleanupFailure(path, reason, !wasFailed));
            db.SaveChanges();
            return WorkflowResult.Fail(reason);
        }

        if (wasFailed)
        {
            Report.RecoveredCopies.Add(path);
        }

        RepoCleanup.Clear(repo);
        Report.ResetCopies.Add(path);
        db.SaveChanges();
        return WorkflowResult.Success;
    }

    /// <summary>
    /// Runs the verified reset again for a Failed or Pending copy, ignoring the backoff (Req 20). It has no confirmation, so
    /// it never stops, releases or blocks work: a held copy is refused and pointed at Reset Repository (D20).
    /// </summary>
    public WorkflowResult Retry(Guid repoId)
    {
        var repo = Load(repoId);
        if (repo is null)
        {
            return WorkflowResult.Fail("Repo not found.");
        }

        if (repo.CleanupStatus == RepoCleanupStatus.None)
        {
            return WorkflowResult.Fail("This copy has no failed cleanup to retry.");
        }

        var holders = _availability.Holders(null).Where(h => h.RepoId == repo.Id).ToList();
        if (holders.Count > 0)
        {
            return WorkflowResult.Fail($"The copy is held by {string.Join(", ", holders.Select(Describe))}; use Reset Repository, which shows the affected work.");
        }

        var path = WorkingCopyAllocator.PathOf(repo);
        if (!Path.IsPathRooted(path))
        {
            return WorkflowResult.Fail($"Repo Group path for {path} is not a full path; set it in Repo Groups.");
        }

        Changed = true;
        var recycled = _availability.Recycle(repo, Report);
        db.SaveChanges();
        return recycled ? WorkflowResult.Success : WorkflowResult.Fail(repo.CleanupError ?? "The copy could not return to its base branch.");
    }

    /// <summary>
    /// Update from remote (Beta 12 R4.6, TASK-046): fast-forwards the copy's current branch through
    /// <see cref="IGitInspector.FastForward"/>. Refuses, changing nothing, when the copy is missing, quarantined, held by a
    /// running agent or a review, dirty, detached, without an upstream or diverged. An idle holder does not block it
    /// (AN-17): a fast-forward of the current branch never switches branch or takes the copy from its Feature.
    /// </summary>
    public WorkflowResult UpdateFromRemote(Guid repoId)
    {
        var repo = Load(repoId);
        if (repo is null)
        {
            return WorkflowResult.Fail("Repo not found.");
        }

        var path = WorkingCopyAllocator.PathOf(repo);
        if (!Path.IsPathRooted(path))
        {
            return WorkflowResult.Fail($"Repo Group path for {path} is not a full path; set it in Repo Groups.");
        }

        if (repo.Missing || !git.Exists(path))
        {
            return WorkflowResult.Fail(RepoAvailability.RecoveryFor(new GitSyncResult(GitSyncOutcome.Missing, null, ""), "", path));
        }

        if (repo.CleanupStatus != RepoCleanupStatus.None)
        {
            var reason = string.IsNullOrWhiteSpace(repo.CleanupError) ? "" : $" ({repo.CleanupError})";
            return WorkflowResult.Fail($"{path} is quarantined: its cleanup is {repo.CleanupStatus.ToString().ToLowerInvariant()}{reason}; use Retry cleanup or Reset Repository first.");
        }

        var holders = _availability.Holders(null).Where(h => h.RepoId == repo.Id).ToList();
        if (holders.FirstOrDefault(h => h.Kind == CopyHolderKind.Review) is { } review)
        {
            return WorkflowResult.Fail($"A review of WI-{review.Number} {review.FeatureName} is running in {path}; wait for the review to finish, then update.");
        }

        if (holders.FirstOrDefault(h => h.IsActive) is { } running)
        {
            return WorkflowResult.Fail($"{Describe(running)} has an agent running in {path}; wait for it to finish, then update.");
        }

        var result = git.FastForward(path);
        var branch = result.Branch ?? "HEAD";
        switch (result.Outcome)
        {
            case GitFastForwardOutcome.Updated:
                Changed = true;
                return WorkflowResult.Success;
            case GitFastForwardOutcome.UpToDate:
                return new WorkflowResult(true, null, $"{branch} in {path}: {result.Output}");
            case GitFastForwardOutcome.Detached:
                return WorkflowResult.Fail($"{path} is on a detached HEAD; check out a branch there, then update.");
            case GitFastForwardOutcome.FetchFailed:
                return WorkflowResult.Fail($"git fetch failed in {path}: {result.Output} Check the network and Git credentials, then update again.");
            case GitFastForwardOutcome.Failed:
                return WorkflowResult.Fail($"The Git state of {path} could not be read: {result.Output}");
            default:
                var outcome = result.Outcome switch
                {
                    GitFastForwardOutcome.Missing => GitSyncOutcome.Missing,
                    GitFastForwardOutcome.Dirty => GitSyncOutcome.Dirty,
                    GitFastForwardOutcome.NoUpstream => GitSyncOutcome.NoUpstream,
                    GitFastForwardOutcome.Diverged => GitSyncOutcome.Diverged,
                    _ => GitSyncOutcome.PullFailed,
                };
                return WorkflowResult.Fail(RepoAvailability.RecoveryFor(new GitSyncResult(outcome, result.Branch, result.Output), branch, path));
        }
    }

    private Repo? Load(Guid repoId) =>
        db.Repos.Include(r => r.RepoGroup).Include(r => r.Project).FirstOrDefault(r => r.Id == repoId);

    private RepoResetPreview Build(Repo repo)
    {
        var path = WorkingCopyAllocator.PathOf(repo);
        var group = repo.RepoGroup?.Name ?? "its group";
        var holders = _availability.Holders(null).Where(h => h.RepoId == repo.Id).ToList();
        var blockers = new List<string>();
        var effects = new List<string>();
        GitStatusSummary? status = null;
        var unpushed = 0;
        string? error = null;
        var target = "";

        if (!Path.IsPathRooted(path))
        {
            blockers.Add($"Repo Group {group} has a path that is not a full path ({path}); set it in Repo Groups.");
        }
        else if (!git.Exists(path))
        {
            blockers.Add($"{path} is missing; restore the folder or Rescan the Repo Group.");
        }
        else
        {
            try
            {
                target = _availability.BaseBranchFor(path);
                status = git.Status(path);
                var remotes = git.Remotes(path);
                if (!remotes.Ok)
                {
                    // Never read as "no remote" (PR #16 review S2): unpushed work could be discarded.
                    blockers.Add($"DevCraft could not read the repository's remotes in {path}: {remotes.Error}");
                }

                unpushed = remotes is { Ok: true, LocalOnly: false } ? git.UnpushedCount(path) : 0;
            }
            catch (Exception exception) when (exception is InvalidOperationException or IOException or System.ComponentModel.Win32Exception)
            {
                error = exception.Message;
                blockers.Add($"The Git state of {path} could not be read: {exception.Message}");
            }
        }

        foreach (var review in holders.Where(h => h.Kind == CopyHolderKind.Review))
        {
            blockers.Add($"A review of WI-{review.Number} {review.FeatureName} is running in {path}; wait for the review to finish, then Reset.");
        }

        foreach (var reader in holders.Where(h => h.Kind == CopyHolderKind.ReadOnly))
        {
            blockers.Add($"WI-{reader.Number} {reader.Title} reads {repo.Project.Name} from {group}; wait for its work in {group} to finish, or cancel or complete it, then Reset.");
        }

        var writers = holders.Where(h => h.Kind == CopyHolderKind.Writes).ToList();
        foreach (var workItem in writers.GroupBy(h => h.WorkItemId))
        {
            var holdsOthers = db.Features.Any(f => f.WorkItemId == workItem.Key && f.RepoId != null && f.RepoId != repo.Id
                                                   && f.Repo!.RepoGroupId == repo.RepoGroupId
                                                   && f.Status != FeatureStatus.Complete && f.Status != FeatureStatus.Canceled);
            if (holdsOthers)
            {
                var first = workItem.First();
                blockers.Add($"WI-{first.Number} {first.Title} also holds other copies in {group}, and its Features must stay in one group; cancel or complete it first.");
            }
        }

        if (status is not null)
        {
            var ownBranch = writers.FirstOrDefault(w => w.Branch is not null && w.Branch == status.Branch);
            if (status.DirtyCount > 0)
            {
                blockers.Add(ownBranch is not null
                    ? $"{path} has {status.DirtyCount} uncommitted change(s) on {ownBranch.FeatureName}'s branch; use Make safe and release on {ownBranch.FeatureName}, then Reset."
                    : $"{path} has {status.DirtyCount} uncommitted change(s); commit and push, or stash, them, then Reset.");
            }
            else if (unpushed > 0 && status.Branch != target)
            {
                blockers.Add(ownBranch is not null
                    ? $"Branch {status.Branch} in {path} has {unpushed} commit(s) on no remote; use Make safe and release on {ownBranch.FeatureName}, then Reset."
                    : $"{status.Branch ?? "HEAD"} in {path} has {unpushed} commit(s) on no remote; push them to a branch, then Reset.");
            }
        }

        foreach (var writer in writers)
        {
            var stop = writer.IsActive ? "stop its running agent, " : "";
            effects.Add($"{writer.FeatureName} (WI-{writer.Number}, {writer.Status}): {stop}release the copy, and block it until you Unblock it.");
        }

        return new RepoResetPreview(repo.Id, path, status?.Branch, status?.Detached ?? false, target, status?.DirtyCount ?? 0, unpushed,
            status?.Upstream, status?.Ahead ?? 0, status?.Behind ?? 0, repo.CleanupStatus, repo.CleanupError, holders, blockers, effects, error);
    }

    /// <summary>Holds one interrupted Feature: no requested run, optionally no copy, and Blocked (a comment when it already is).</summary>
    private void Hold(Guid featureId, string message, bool release)
    {
        var feature = db.Features.Single(f => f.Id == featureId);
        feature.RunRequested = false;
        if (release)
        {
            feature.RepoId = null;
            feature.Repo = null;
        }

        db.SaveChanges();
        if (feature.Status == FeatureStatus.Blocked)
        {
            _features.Comment(featureId, LogAuthor.Operator, message);
        }
        else
        {
            _features.Block(featureId, LogAuthor.Operator, message);
        }
    }

    private static string Describe(CopyHolder holder) => holder.Kind switch
    {
        CopyHolderKind.Writes => $"WI-{holder.Number} {holder.FeatureName} ({holder.Status})",
        CopyHolderKind.Review => $"the review of WI-{holder.Number} {holder.FeatureName}",
        _ => $"WI-{holder.Number} {holder.Title} (reads it)",
    };
}
