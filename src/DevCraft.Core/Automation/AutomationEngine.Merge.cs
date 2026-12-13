using DevCraft.Core.Domain;
using DevCraft.Core.Workflow.AutoMerge;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Core.Automation;

/// <summary>The automatic merge part of a pass (WI-145): every Feature in Approval gets its current status and reason.</summary>
public sealed partial class AutomationEngine
{
    private readonly MergeStateStore _mergeStates = new(db, clock);

    private readonly AutoMergeReader _merges = new(db, options, git, localGit ?? new Git.LocalGit(), autoMerge ?? AutoMergeSwitchOff.Instance, clock, folders);

    /// <summary>Records the status of each Feature in Approval, oldest first; the store logs only a new reason (R44).</summary>
    private void RecordMergeStates()
    {
        foreach (var feature in ApprovalFeatures())
        {
            var input = _merges.Read(feature);
            _mergeStates.RecordReviewers(feature, input.Reviewers);
            _mergeStates.Record(feature, AutoMergeEvaluator.Evaluate(input));
        }
    }

    private List<Feature> ApprovalFeatures() => db.Features
        .Include(f => f.Project).Include(f => f.WorkItem).Include(f => f.Repo).ThenInclude(r => r!.RepoGroup)
        .Where(f => f.Status == FeatureStatus.Approval)
        .OrderBy(f => f.StatusChangedAt)
        .ToList();
}
