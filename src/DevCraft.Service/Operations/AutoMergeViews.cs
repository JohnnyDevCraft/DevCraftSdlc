using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Automation;
using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using DevCraft.Core.Git;
using DevCraft.Core.Workflow.AutoMerge;

namespace DevCraft.Service.Operations;

/// <summary>
/// The automatic merge status the API returns (WI-145 R6): evaluated live from stored data and the two switches, never with
/// a <c>gh</c> call. A completed Feature shows the status it was merged with (R42).
/// </summary>
public sealed class AutoMergeViews(AutomationOptions options, IGitInspector git, ILocalGit localGit, IAutoMergeSwitch master, ReviewFolders folders)
{
    /// <summary>Null when the Feature is not in Approval and was not merged from it.</summary>
    public (AutoMergeView View, IReadOnlyList<AutoMergeReasonView> Reasons)? For(DevCraftDbContext db, Feature feature)
    {
        if (feature.Status == FeatureStatus.Approval)
        {
            var decision = new AutoMergeReader(db, options, git, localGit, master, folders: folders).Decide(feature);
            return (new AutoMergeView(decision.Status, decision.Reason.Text, decision.SwitchesOn, decision.SwitchText),
                decision.Reasons.Select(r => new AutoMergeReasonView(r.Code, r.Text)).ToList());
        }

        if (feature.Status != FeatureStatus.Complete || MergeStateStore.Find(db, feature.Id) is not { } state)
        {
            return null;
        }

        var (project, service) = (feature.Project.AutoMerge, master.Enabled);
        var reasons = new List<AutoMergeReasonView> { new(state.ReasonCode ?? "", state.ReasonText ?? "") };
        if (CleanupOf(db, feature) is { } cleanup)
        {
            reasons.Add(cleanup);
        }

        return (new AutoMergeView(state.Status, string.Join(" ", reasons.Select(r => r.Text)), project && service, AutoMergeReasons.SwitchText(project, service)), reasons);
    }

    /// <summary>What is left to do with the Feature's copy (R43). Nothing once another Feature used that copy: its state is no longer this one's.</summary>
    private static AutoMergeReasonView? CleanupOf(DevCraftDbContext db, Feature feature)
    {
        var repo = db.Repos.Find(feature.RepoId);
        if (repo is null || repo.CleanupStatus == RepoCleanupStatus.None
            || db.Features.Any(f => f.RepoId == feature.RepoId && f.Id != feature.Id && f.StatusChangedAt > feature.StatusChangedAt))
        {
            return null;
        }

        return repo.CleanupStatus == RepoCleanupStatus.Failed
            ? new AutoMergeReasonView("cleanup-failed", $"Its working copy could not be cleaned up: {repo.CleanupError}")
            : new AutoMergeReasonView("cleanup-pending", "Its working copy is waiting to be cleaned up.");
    }
}
