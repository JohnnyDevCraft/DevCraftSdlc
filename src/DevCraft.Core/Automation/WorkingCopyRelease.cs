using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using DevCraft.Core.Workflow;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Core.Automation;

/// <summary>
/// Frees a Feature's working copy for other Work Items (AFC-10b, AFC-10c). Release never runs git and is allowed only
/// when no work can be stranded; Make safe and release commits, pushes and switches the copy to the base branch first,
/// on the operator's explicit action.
/// </summary>
public sealed class WorkingCopyRelease(DevCraftDbContext db, IGitInspector git, string baseBranch, IClock clock)
{
    public WorkflowResult ReleaseCopy(Guid featureId)
    {
        var (feature, path, error) = Load(featureId);
        if (feature is null)
        {
            return WorkflowResult.Fail(error!);
        }

        if (!string.IsNullOrWhiteSpace(feature.Branch) && git.Exists(path!))
        {
            var current = git.CurrentBranch(path!);
            var target = BaseBranch(path!);
            if (current != target || git.IsDirty(path!))
            {
                var on = current == feature.Branch ? $"has branch {feature.Branch} checked out in {path}" : $"has its copy {path} on {current ?? "a detached HEAD"}";
                var dirty = git.IsDirty(path!) ? " with uncommitted changes" : "";
                return WorkflowResult.Fail($"{feature.Name} {on}{dirty}; commit and push, or switch the copy to {target} first.");
            }
        }

        Release(feature, "Working copy released by the operator.");
        return WorkflowResult.Success;
    }

    public WorkflowResult MakeSafeAndRelease(Guid featureId)
    {
        var (feature, path, error) = Load(featureId);
        if (feature is null)
        {
            return WorkflowResult.Fail(error!);
        }

        var target = BaseBranch(path!);
        var current = git.CurrentBranch(path!);
        if (string.IsNullOrWhiteSpace(feature.Branch) || current != feature.Branch || current == target)
        {
            return WorkflowResult.Fail($"Make safe and release needs the copy {path} on the Feature's own branch, not on {target}.");
        }

        // Read before anything is written: a Git error is never "no remote", so it never skips the push (PR #16 review S2).
        var remotes = git.Remotes(path!);
        if (!remotes.Ok)
        {
            return WorkflowResult.Fail($"DevCraft could not read the repository's remotes, so nothing was committed or pushed. {remotes.Error} The copy is still assigned.");
        }

        var added = git.AddAll(path!);
        if (!added.Ok)
        {
            return Failed("add", added);
        }

        if (git.HasStagedChanges(path!))
        {
            var workItem = db.WorkItems.Single(w => w.Id == feature.WorkItemId);
            var committed = git.Commit(path!, $"{workItem.TitleId} {feature.Name}: work in progress, released by DevCraft");
            if (!committed.Ok)
            {
                return Failed("commit", committed);
            }
        }

        // A repository with no remote keeps the commit on the Feature's branch in the same repository; nothing is pushed
        // (WI-143 R7.4, R7.5).
        var localOnly = remotes.LocalOnly;
        if (!localOnly)
        {
            var pushed = git.PushWithUpstream(path!, feature.Branch!);
            if (!pushed.Ok)
            {
                return Failed("push", pushed);
            }
        }

        var reset = git.ResetToBase(path!, target);
        if (!reset.Succeeded)
        {
            // The work is safe on the remote, so the Feature is released; the copy stays quarantined until it is fixed.
            var reason = RepoAvailability.RecoveryFor(reset, target, path!);
            RepoCleanup.MarkFailed(feature.Repo!, reason, clock.UtcNow);
            var warning = $"{feature.Branch} was pushed and the Feature released, but the copy could not return to {target}: {reason} " +
                          "It is held back from new work until Retry cleanup succeeds.";
            Release(feature, warning);
            return new WorkflowResult(true, null, warning);
        }

        RepoCleanup.Clear(feature.Repo!);
        Release(feature, localOnly
            ? $"Working copy made safe (committed on {feature.Branch}, which stays in the local-only repository; switched to {target}) and released by the operator."
            : $"Working copy made safe (committed, pushed {feature.Branch}, switched to {target}) and released by the operator.");
        return WorkflowResult.Success;

        static WorkflowResult Failed(string step, GitResult result) =>
            WorkflowResult.Fail($"git {step} failed: {result.Output.Trim()} The copy is still assigned.");
    }

    private (Feature? Feature, string? Path, string? Error) Load(Guid featureId)
    {
        var feature = db.Features.Include(f => f.Repo).ThenInclude(r => r!.RepoGroup).FirstOrDefault(f => f.Id == featureId);
        if (feature is null)
        {
            return (null, null, "Feature not found.");
        }

        if (feature.Repo is null)
        {
            return (null, null, "This Feature holds no working copy.");
        }

        if (feature.IsActive)
        {
            return (null, null, "An agent is working on this Feature; wait for it to finish.");
        }

        return (feature, WorkingCopyAllocator.PathOf(feature.Repo), null);
    }

    private string BaseBranch(string path) => string.IsNullOrWhiteSpace(baseBranch) ? git.DefaultBranch(path) : baseBranch;

    private void Release(Feature feature, string message)
    {
        feature.RepoId = null;
        feature.Repo = null;
        new FeatureWorkflow(db, clock).AddLog(feature, LogType.Comment, feature.Status, message, LogAuthor.Operator, systemResolved: true);
        db.SaveChanges();
    }
}
