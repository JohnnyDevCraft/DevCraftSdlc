using DevCraft.Core.Automation;
using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using DevCraft.Core.Workflow;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Core.Git;

/// <summary>
/// Merge Locally for a Feature whose repository has no remote (WI-143 R10). An unconfirmed call previews; a confirmed call
/// runs the preflight in order and refuses, touching nothing, at the first failure. The merge is
/// <c>git checkout &lt;base&gt; --</c> then <c>git merge --no-ff</c> of the verified tip commit, with the usual
/// "Merge branch" message; on success the outcome is recorded and the Feature completes through the existing flow. DevCraft never aborts, resets, stashes, cleans or pushes
/// (D5). A reviewed commit already on the base is recorded as merged by hand. Only the operator's endpoint and the automatic merge (WI-145 R38) call this;
/// the caller holds the engine gate so merges run one at a time.
/// </summary>
public sealed class LocalMerge(DevCraftDbContext db, ILocalGit git, IClock clock, string? configuredBase, LogAuthor? author = null)
{
    /// <summary><c>git merge-tree --write-tree</c>, the conflict preview, needs Git 2.38.</summary>
    public static readonly Version MinimumGit = new(2, 38);

    public const string Method = "git merge --no-ff";

    /// <summary>The merge commit's message: what <c>git merge --no-edit &lt;branch&gt;</c> would write.</summary>
    public static string CommitMessage(string featureBranch) => $"Merge branch '{featureBranch}'";

    /// <summary>The start entry written before the merge, so a retry after a restart can tell DevCraft's merge from a manual one.</summary>
    public const string StartPrefix = "Merge Locally started:";

    /// <summary>Starts the entry a failed merge writes; it covers the start entry before it (PR #16 review S1).</summary>
    public const string FailedPrefix = "Merge Locally failed:";

    /// <summary>The operator, or DevCraft for its automatic merge (WI-145 R38).</summary>
    private readonly LogAuthor _author = author ?? LogAuthor.Operator;

    private readonly FeatureWorkflow _workflow = new(db, clock);

    /// <summary>Whether the clients offer Merge Locally, read without changing anything (R10.10).</summary>
    public LocalMergeEligibility Eligibility(Feature feature)
    {
        var (target, refusal) = Resolve(feature);
        if (refusal is not null)
        {
            return new LocalMergeEligibility(false, refusal);
        }

        return target!.ReviewedCommit == target.Tip
            ? new LocalMergeEligibility(true, null)
            : new LocalMergeEligibility(false, NotReviewed(feature, target));
    }

    /// <summary>Why the tip is not bound: a review that did not complete names its reviewer (PR #16 review B1).</summary>
    private string NotReviewed(Feature feature, LocalMergeTarget target) =>
        IncompleteReviews.NotCompleted(db, feature, target.Tip) is { Count: > 0 } names
            ? LocalMergeText.ReviewIncomplete(target, names)
            : LocalMergeText.NotReviewed(target);

    /// <param name="expectedTree">The tree that was built and tested; a merge with any other result is refused (WI-145 R38).</param>
    public LocalMergeOutcome Merge(Guid featureId, bool confirmed, string? expectedCommit, string? expectedTree = null)
    {
        var feature = Load(featureId);
        if (feature is null)
        {
            return new LocalMergeOutcome(LocalMergeOutcomeKind.NotFound, "Feature not found.");
        }

        var (target, refusal) = Resolve(feature);
        if (refusal is not null)
        {
            return LocalMergeOutcome.Refused(refusal, target);
        }

        // Already on the base: DevCraft's own merge interrupted before it was recorded, or a merge made by hand (R10.6, R10.7).
        // A preview never completes the Feature (PR #16 review S1): DevCraft's interrupted merge is recorded only once confirmed.
        if (IsOnBase(target!))
        {
            if (!confirmed && StartedByDevCraft(feature))
            {
                return new LocalMergeOutcome(LocalMergeOutcomeKind.Preview, LocalMergeText.InterruptedOnBase(target!), target);
            }

            return Recognised(feature, target!)!;
        }

        if (target!.ReviewedCommit != target.Tip)
        {
            // A moved tip makes the reviews stale; the engine clears the binding and queues new reviews (R8.5). Nothing is
            // written here, so a preview never changes the Feature (PR #16 review nit).
            return LocalMergeOutcome.Refused(NotReviewed(feature, target), target);
        }

        if (!confirmed)
        {
            return new LocalMergeOutcome(LocalMergeOutcomeKind.Preview, LocalMergeText.Preview(target), target);
        }

        if (expectedCommit != target.Tip)
        {
            return LocalMergeOutcome.Refused(LocalMergeText.Changed(target, expectedCommit), target);
        }

        if (Preflight(feature, target, expectedTree) is { } stopped)
        {
            return stopped;
        }

        return Run(feature, target, expectedTree);
    }

    /// <summary>Re-reads the repository (R10.7): records a merge made by hand, else says what still stands in the way.</summary>
    public LocalMergeOutcome Recheck(Guid featureId)
    {
        var feature = Load(featureId);
        if (feature is null)
        {
            return new LocalMergeOutcome(LocalMergeOutcomeKind.NotFound, "Feature not found.");
        }

        var (target, refusal) = Resolve(feature);
        if (refusal is not null)
        {
            return LocalMergeOutcome.Refused(refusal, target);
        }

        return Recognised(feature, target!) ?? LocalMergeOutcome.Refused(LocalMergeText.NotOnBase(target!), target);
    }

    /// <summary>Writes the start entry; public so a test can stand in for a merge interrupted by a restart.</summary>
    public void RecordStart(Guid featureId, LocalMergeTarget target)
    {
        var feature = Load(featureId)!;
        _workflow.AddLog(feature, LogType.Comment, FeatureStatus.Approval,
            $"{StartPrefix} merging {target.FeatureBranch} at {target.Tip} into {target.BaseBranch} in {target.Path}.", _author);
        db.SaveChanges();
    }

    /// <summary>
    /// The checks every call shares, in order (R10.1, R10.3): Approval, no open run, a copy, readable remotes and none,
    /// a resolved base, a feature branch that exists. The target is returned once the refs resolve.
    /// </summary>
    private (LocalMergeTarget? Target, string? Refusal) Resolve(Feature feature)
    {
        if (feature.Status != FeatureStatus.Approval)
        {
            return (null, LocalMergeText.NotApproval(feature.Status));
        }

        if (db.AgentRuns.Any(r => r.FeatureId == feature.Id && r.EndedAt == null))
        {
            return (null, LocalMergeText.OpenRun);
        }

        if (feature.Repo is null)
        {
            return (null, LocalMergeText.NoCopy);
        }

        var path = WorkingCopyAllocator.PathOf(feature.Repo);
        if (!Directory.Exists(path))
        {
            return (null, LocalMergeText.Missing(path));
        }

        var remotes = git.Remotes(path);
        if (!remotes.Ok)
        {
            return (null, LocalMergeText.RemotesUnreadable(remotes.Error));
        }

        if (!remotes.LocalOnly)
        {
            return (null, LocalMergeText.HasRemote(path));
        }

        var resolved = git.ResolveLocalBase(path, configuredBase);
        if (resolved.Branch is null)
        {
            return (null, resolved.Error);
        }

        if (string.IsNullOrWhiteSpace(feature.Branch) || git.Tip(path, feature.Branch) is not { } tip)
        {
            return (null, LocalMergeText.NoBranch(feature.Branch, path));
        }

        return (new LocalMergeTarget(path, feature.Branch, resolved.Branch, tip, feature.ReviewedCommit), null);
    }

    /// <summary>
    /// The reviewed commit (or the tip, before any review) is an ancestor of the base (R10.7). That covers a no-ff merge
    /// commit whose second parent is the commit and a fast-forward; a squash or a missing branch is not evidence.
    /// </summary>
    private LocalMergeOutcome? Recognised(Feature feature, LocalMergeTarget target)
    {
        if (!IsOnBase(target))
        {
            return null;
        }

        var baseTip = git.Tip(target.Path, target.BaseBranch);
        if (StartedByDevCraft(feature))
        {
            return Record(feature, target, baseTip, LocalMergeStatus.Merged);
        }

        feature.LocalMergeStatus = LocalMergeStatus.MergedManually;
        feature.MergeTargetCommit = baseTip;
        feature.MergedAt = clock.UtcNow;
        _workflow.AddLog(feature, LogType.Comment, FeatureStatus.Approval, LocalMergeText.MergedManually(target, baseTip), LogAuthor.Operator);
        db.SaveChanges();
        return new LocalMergeOutcome(LocalMergeOutcomeKind.MergedManually, LocalMergeText.MergedManually(target, baseTip), target);
    }

    /// <summary>DevCraft's automatic merge reached the base and the service stopped before it was recorded (WI-145 R38).</summary>
    public bool InterruptedByDevCraft(Feature feature) =>
        LatestStart(feature) is { Origin: LogAuthor.DevCraftOrigin } && Resolve(feature).Target is { } target && IsOnBase(target);

    private bool IsOnBase(LocalMergeTarget target) =>
        git.IsAncestor(target.Path, target.ReviewedCommit ?? target.Tip, target.BaseBranch);

    /// <summary>
    /// The latest Merge Locally start or failure entry since the Feature's latest move to Approval is a start: DevCraft's
    /// merge ran and no result was recorded (a restart). After a failure, a merge on the base was made by hand (S1, R10.7).
    /// </summary>
    private bool StartedByDevCraft(Feature feature) => LatestStart(feature) is not null;

    private FeatureLog? LatestStart(Feature feature)
    {
        var since = feature.StatusChangedAt;
        var latest = db.FeatureLogs.AsNoTracking()
            .Where(l => l.FeatureId == feature.Id && l.Type == LogType.Comment && l.LogDate >= since && l.Content != null)
            .AsEnumerable()
            .Where(l => l.Content!.StartsWith(StartPrefix, StringComparison.Ordinal) || l.Content.StartsWith(FailedPrefix, StringComparison.Ordinal))
            .MaxBy(l => l.LogDate);
        return latest?.Content!.StartsWith(StartPrefix, StringComparison.Ordinal) == true ? latest : null;
    }

    /// <summary>The confirmed-merge checks after the refs, in order; nothing is changed by any of them (R10.3).</summary>
    private LocalMergeOutcome? Preflight(Feature feature, LocalMergeTarget target, string? expectedTree)
    {
        var version = git.GitVersion();
        if (version is null || version < MinimumGit)
        {
            return LocalMergeOutcome.Refused(LocalMergeText.OldGit(version), target);
        }

        var full = Path.GetFullPath(target.Path).TrimEnd(Path.DirectorySeparatorChar);
        var elsewhere = git.Worktrees(target.Path)
            .FirstOrDefault(w => w.Branch == target.BaseBranch && !SamePath(w.Path, full));
        if (elsewhere is not null)
        {
            return LocalMergeOutcome.Refused(LocalMergeText.BaseInWorktree(target, elsewhere.Path), target);
        }

        if (!git.IsClean(target.Path))
        {
            return LocalMergeOutcome.Refused(LocalMergeText.Dirty(target.Path), target);
        }

        if (git.OperationInProgress(target.Path))
        {
            return LocalMergeOutcome.Refused(LocalMergeText.InProgress(target.Path), target);
        }

        var holder = db.Features.AsNoTracking()
            .Where(f => f.RepoId == feature.RepoId && f.Id != feature.Id
                        && f.Status != FeatureStatus.Complete && f.Status != FeatureStatus.Canceled)
            .Select(f => f.Name)
            .FirstOrDefault();
        if (holder is not null)
        {
            return LocalMergeOutcome.Refused(LocalMergeText.Held(target.Path, holder), target);
        }

        if (!git.HasIdentity(target.Path))
        {
            return LocalMergeOutcome.Refused(LocalMergeText.NoIdentity(target.Path), target);
        }

        var preview = git.MergePreview(target.Path, target.BaseBranch, target.FeatureBranch);
        if (preview.Error is not null)
        {
            return LocalMergeOutcome.Refused(preview.Error, target);
        }

        if (preview.Clean && expectedTree is not null && preview.Tree != expectedTree)
        {
            return LocalMergeOutcome.Refused(LocalMergeText.NotValidated(target), target);
        }

        return preview.Clean
            ? null
            : new LocalMergeOutcome(LocalMergeOutcomeKind.Refused, LocalMergeText.Conflicts(target, preview.ConflictPaths), target, preview.ConflictPaths);
    }

    private LocalMergeOutcome Run(Feature feature, LocalMergeTarget target, string? expectedTree)
    {
        RecordStart(feature.Id, target);
        var checkout = git.Checkout(target.Path, target.BaseBranch);
        if (!checkout.Ok)
        {
            return Fail(feature, target, LocalMergeText.CheckoutFailed(target, checkout.Output));
        }

        var merged = git.MergeNoFf(target.Path, target.FeatureBranch, target.Tip);
        if (!merged.Ok)
        {
            // A merge Git left in progress (a hook or signing failure) is left exactly as it is: never aborted (D5).
            if (git.OperationInProgress(target.Path))
            {
                return Fail(feature, target, LocalMergeText.LeftInProgress(target, merged.Output));
            }

            var back = git.Checkout(target.Path, target.FeatureBranch);
            return Fail(feature, target, LocalMergeText.MergeFailed(target, merged.Output, back.Ok));
        }

        var head = git.Tip(target.Path, "HEAD");
        if (git.SecondParent(target.Path, "HEAD") != target.Tip)
        {
            return Fail(feature, target, LocalMergeText.Unverified(target, head));
        }

        if (expectedTree is not null && git.TreeOf(target.Path, "HEAD") != expectedTree)
        {
            return Fail(feature, target, LocalMergeText.OtherTree(target, head));
        }

        return Record(feature, target, head, LocalMergeStatus.Merged);
    }

    /// <summary>Records DevCraft's merge and completes the Feature through the existing flow; the copy is marked for cleanup (R10.5).</summary>
    private LocalMergeOutcome Record(Feature feature, LocalMergeTarget target, string? mergeCommit, LocalMergeStatus status)
    {
        feature.LocalMergeStatus = status;
        feature.MergeTargetCommit = mergeCommit;
        feature.MergedAt = clock.UtcNow;
        _workflow.AddLog(feature, LogType.Comment, FeatureStatus.Approval, LocalMergeText.Merged(target, mergeCommit), _author);
        db.SaveChanges();
        var completed = _workflow.CompleteFromApproval(feature.Id, pullRequestMerged: true, confirmed: true, _author,
            mergedByDevCraft: _author == LogAuthor.DevCraft);
        var message = completed.Ok
            ? LocalMergeText.Merged(target, mergeCommit) + " The Feature is Complete."
            : LocalMergeText.Merged(target, mergeCommit) + " " + completed.Error;
        return new LocalMergeOutcome(LocalMergeOutcomeKind.Merged, message, target);
    }

    private LocalMergeOutcome Fail(Feature feature, LocalMergeTarget target, string message)
    {
        feature.LocalMergeStatus = LocalMergeStatus.Failed;
        _workflow.AddLog(feature, LogType.Comment, FeatureStatus.Approval, $"{FailedPrefix} {message}", _author);
        db.SaveChanges();
        return new LocalMergeOutcome(LocalMergeOutcomeKind.Failed, message, target);
    }

    private Feature? Load(Guid id) =>
        db.Features.Include(f => f.Repo).ThenInclude(r => r!.RepoGroup).FirstOrDefault(f => f.Id == id);

    private static bool SamePath(string candidate, string full)
    {
        var resolved = Path.GetFullPath(candidate).TrimEnd(Path.DirectorySeparatorChar);
        if (string.Equals(resolved, full, StringComparison.Ordinal))
        {
            return true;
        }

        // macOS reports /private/var for /var; compare the resolved real paths too.
        return string.Equals(RealPath(resolved), RealPath(full), StringComparison.Ordinal);
    }

    private static string RealPath(string path)
    {
        try
        {
            var info = new DirectoryInfo(path);
            var target = info.ResolveLinkTarget(returnFinalTarget: true);
            var resolved = target?.FullName ?? info.FullName;
            return resolved.StartsWith("/private/", StringComparison.Ordinal) ? resolved["/private".Length..] : resolved;
        }
        catch (IOException)
        {
            return path;
        }
    }
}
