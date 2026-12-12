using DevCraft.Core.Automation;
using DevCraft.Core.Data;
using DevCraft.Core.Domain;

namespace DevCraft.Core.Workflow.AutoMerge;

/// <summary>
/// What holds an automatic merge whatever the reviews and checks say (WI-145 R41). The automation level is not here on
/// purpose: the two switches are the authorization. "Not in Approval" is the evaluator's own first rule.
/// </summary>
public sealed class AutoMergeHolds(DevCraftDbContext db, AutomationOptions options, IGitInspector git)
{
    /// <param name="localOnly">Another open Feature on the copy matters only when the merge happens in that copy.</param>
    public IReadOnlyList<AutoMergeReason> For(Feature feature, bool localOnly)
    {
        var holds = new List<AutoMergeReason>();
        if (options.Stopping)
        {
            holds.Add(AutoMergeReasons.Stopping);
        }

        if (feature.Repo is not { } repo || !git.Exists(WorkingCopyAllocator.PathOf(repo)))
        {
            holds.Add(AutoMergeReasons.MissingCopy);
        }
        else
        {
            if (repo.RepoGroup is { IsLocked: true } group)
            {
                holds.Add(AutoMergeReasons.LockedGroup(group.Name));
            }

            if (repo.CleanupStatus != RepoCleanupStatus.None)
            {
                holds.Add(AutoMergeReasons.Quarantined(repo.CleanupError));
            }

            if (localOnly && db.Features.FirstOrDefault(f => f.Id != feature.Id && f.RepoId == repo.Id
                    && f.Status != FeatureStatus.Complete && f.Status != FeatureStatus.Canceled) is { } other)
            {
                holds.Add(AutoMergeReasons.SharedCopy(other.Name));
            }
        }

        if (db.AgentRuns.Any(r => r.FeatureId == feature.Id && r.EndedAt == null))
        {
            holds.Add(AutoMergeReasons.OpenRun);
        }

        return holds;
    }
}
