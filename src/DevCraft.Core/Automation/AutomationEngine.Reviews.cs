using DevCraft.Core.Domain;
using DevCraft.Core.Workflow;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Core.Automation;

/// <summary>Starting the reviews of Features in Approval, one at a time and each at one commit (AU-12, WI-143 R8, WI-145 R12).</summary>
public sealed partial class AutomationEngine
{
    private void AddReviewCandidates(List<(DateTime, Guid?, Func<bool>)> candidates)
    {
        var features = db.Features.Include(f => f.Repo).ThenInclude(r => r!.RepoGroup)
            .Where(f => f.Status == FeatureStatus.Approval && (f.PullRequestUrl != null || (f.RepoId != null && f.Branch != null)))
            .ToList();
        foreach (var feature in features)
        {
            // A Feature with no PR has a review target only when its copy is local-only (R8.1); the tip is read every tick.
            // A pull request's head is the one the last read saw: no read, no review.
            var local = feature.PullRequestUrl is null ? LocalReviewOf(feature) : null;
            if ((local?.Tip ?? PolledHead(feature)) is not { } commit || HasOpenReview(feature.Id)
                || db.AgentRuns.Any(r => r.FeatureId == feature.Id && r.Kind == AgentRunKind.BuildTest && r.EndedAt == null))
            {
                continue;
            }

            var next = NextReviewer(feature, commit);
            if (local is not null)
            {
                // Only reviews that completed bind the commit Merge Locally merges (PR #16 review B1, R8.5).
                var completed = ReviewsAt(feature, commit).Where(r => r.Outcome == AgentRunOutcome.Completed).Select(r => r.ReviewAgentId).ToHashSet();
                BindReviewedCommit(feature, AgentSelector.ReviewAgentsFor(db, feature.ProjectId).All(a => completed.Contains(a.Id)) ? commit : null);
            }

            if (next is null)
            {
                if (feature.RunRequested)
                {
                    feature.RunRequested = false;
                    db.SaveChanges();
                }

                continue;
            }

            // A local review reads the Feature's own copy: the branch exists nowhere else (D6, R8.3).
            var workingDirectory = local is null ? ReadyReviewFolder(feature, commit) : WorkingCopyAllocator.PathOf(feature.Repo!);
            if (workingDirectory is null)
            {
                continue;
            }

            candidates.Add((feature.StatusChangedAt, feature.Id, () => LaunchReview(feature, next, commit, workingDirectory, local)));
        }
    }

    private bool LaunchReview(Feature feature, ReviewAgent agent, string commit, string workingDirectory, LocalReview? local)
    {
        var run = new AgentRun
        {
            Kind = AgentRunKind.Review,
            FeatureId = feature.Id,
            ReviewAgentId = agent.Id,
            Status = FeatureStatus.Approval,
            StartedAt = clock.UtcNow,
            ReviewedCommit = commit,
        };
        var baseCommit = local is null ? Workflow.AutoMerge.MergeStateStore.Find(db, feature.Id)?.BaseCommit : null;
        var prompt = prompts.BuildReview(feature, agent, run, workingDirectory, local, baseCommit);
        return Launch(run, agent.System, agent.Model.Value, agent.ThinkingLevel?.Value, workingDirectory, prompt, feature, new LogAuthor(null, agent.Id));
    }

    /// <summary>The prepared copy, checked again now: it must still stand clean on the commit.</summary>
    private string? ReadyReviewFolder(Feature feature, string commit)
    {
        if (reviewFolders.ReadyPath(feature.Id, commit) is not { } path)
        {
            return null;
        }

        if (git.Exists(path) && git.HeadCommit(path) == commit && !git.IsDirty(path))
        {
            return path;
        }

        reviewFolders.Release(feature.Id);
        return null;
    }

    /// <summary>
    /// The next reviewer to start at this commit, or null. Any run there, whatever its outcome, stops a reviewer from
    /// relaunching on every tick. After the operator's Run only an approval, and runs started since the request, count
    /// (PR #16 review B1, WI-145 R12).
    /// </summary>
    private ReviewAgent? NextReviewer(Feature feature, string commit)
    {
        var retryFrom = feature.RunRequested ? IncompleteReviews.RetryRequestedAt(db, feature) : null;
        var settled = ReviewsAt(feature, commit)
            .GroupBy(r => r.ReviewAgentId)
            .Where(g => g.MaxBy(r => r.StartedAt) is { } latest
                        && (retryFrom is null || latest.StartedAt >= retryFrom
                            || latest is { Outcome: AgentRunOutcome.Completed, ReviewVerdict: ReviewVerdict.Approved }))
            .Select(g => g.Key)
            .ToHashSet();
        return AgentSelector.ReviewAgentsFor(db, feature.ProjectId).FirstOrDefault(a => !settled.Contains(a.Id));
    }

    /// <summary>The review runs at this commit since the move to Approval (R8.5, D14).</summary>
    private List<AgentRun> ReviewsAt(Feature feature, string commit) => db.AgentRuns
        .Where(r => r.FeatureId == feature.Id && r.Kind == AgentRunKind.Review && r.StartedAt >= feature.StatusChangedAt && r.ReviewedCommit == commit)
        .ToList();

    private LocalReview? LocalReviewOf(Feature feature) => new LocalReviewReader(options, git, _local).Of(feature);

    /// <summary>
    /// The commit every current review agrees on, or null while one is missing or the tip moved (R8.5, TASK-049).
    /// Saved only when it changes.
    /// </summary>
    private void BindReviewedCommit(Feature feature, string? commit)
    {
        if (feature.ReviewedCommit != commit)
        {
            feature.ReviewedCommit = commit;
            db.SaveChanges();
        }
    }
}
