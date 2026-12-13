using DevCraft.Core.Domain;
using DevCraft.Core.Git;
using DevCraft.Core.Workflow.AutoMerge;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Core.Automation;

/// <summary>The copies pull request reviews read, each put on the polled commit first (WI-145 R12).</summary>
public sealed partial class AutomationEngine
{
    /// <summary>Features in Approval with a reviewer to start and no copy that is ready at the polled head.</summary>
    public IReadOnlyList<Guid> FeaturesWithoutReviewFolder() => options.Stopping
        ? []
        : ApprovalFeatures()
            .Where(f => PolledHead(f) is { } head && BranchNames.IsSafe(f.Branch) && !HasOpenReview(f.Id)
                        && reviewFolders.ReadyPath(f.Id, head) is null && NextReviewer(f, head) is not null)
            .Select(f => f.Id)
            .ToList();

    /// <summary>The next copy to prepare, reserved; null when every one was tried or is taken.</summary>
    public ReviewFolderRequest? ReserveReviewFolder(Guid featureId, IReadOnlySet<Guid> tried)
    {
        var feature = ApprovalFeatures().FirstOrDefault(f => f.Id == featureId);
        if (options.Stopping || feature is null || PolledHead(feature) is not { } head)
        {
            return null;
        }

        var busy = db.AgentRuns.Where(r => r.EndedAt == null && r.WorkingDirectory != null).Select(r => r.WorkingDirectory!).ToHashSet();
        // A free copy in an unlocked review group, else the Feature's own copy (RG-8, RG-15, WI-143 R4.10).
        var copies = db.Repos.Include(r => r.RepoGroup)
            .Where(r => r.ProjectId == feature.ProjectId && r.RepoGroup != null && r.RepoGroup.ForPrs && !r.RepoGroup.IsLocked
                        && r.CleanupStatus == RepoCleanupStatus.None)
            .OrderBy(r => r.RepoGroup!.SortOrder)
            .ToList();
        if (feature.Repo is { } own)
        {
            copies.Add(own);
        }

        foreach (var repo in copies.Where(r => !tried.Contains(r.Id)))
        {
            var path = WorkingCopyAllocator.PathOf(repo);
            if (!busy.Contains(path) && reviewFolders.TryReserve(featureId, repo.Id, path, head))
            {
                return new ReviewFolderRequest(featureId, repo.Id, path, feature.Branch!, head);
            }
        }

        reviewFolders.Release(featureId);
        return null;
    }

    /// <summary>True when the copy is ready and still wanted; otherwise it is released.</summary>
    public bool FinishReviewFolder(ReviewFolderRequest request, bool prepared)
    {
        var feature = ApprovalFeatures().FirstOrDefault(f => f.Id == request.FeatureId);
        if (prepared && feature is not null && PolledHead(feature) == request.Commit)
        {
            reviewFolders.MarkReady(request.FeatureId, request.Commit);
            return true;
        }

        reviewFolders.Release(request.FeatureId);
        return false;
    }

    /// <summary>Shows why no copy could be prepared, only after every one was tried. True when that reason is new.</summary>
    public bool FailReviewFolder(Guid featureId, string problem)
    {
        if (ApprovalFeatures().FirstOrDefault(f => f.Id == featureId) is not { } feature)
        {
            return false;
        }

        reviewFolders.SetProblem(featureId, problem);
        return _mergeStates.Record(feature, _merges.Decide(feature));
    }

    /// <summary>Lets go of copies whose reviews at that commit are over, whose head moved or whose Feature left Approval.</summary>
    private void ReleaseReviewFolders()
    {
        var waiting = ApprovalFeatures().ToDictionary(f => f.Id);
        foreach (var feature in waiting.Values.Where(f => reviewFolders.ProblemOf(f.Id) is not null))
        {
            if (PolledHead(feature) is not { } head || NextReviewer(feature, head) is null)
            {
                reviewFolders.SetProblem(feature.Id, null);
            }
        }

        foreach (var folder in reviewFolders.All().Where(f => f.Ready && !HasOpenReview(f.FeatureId)))
        {
            if (!waiting.TryGetValue(folder.FeatureId, out var feature) || PolledHead(feature) != folder.Commit || NextReviewer(feature, folder.Commit) is null)
            {
                reviewFolders.Release(folder.FeatureId);
            }
        }
    }

    /// <summary>The head GitHub last reported for an open pull request; reviews are only for that commit.</summary>
    private string? PolledHead(Feature feature) =>
        feature.PullRequestUrl is not null && MergeStateStore.Find(db, feature.Id) is { Snapshot: { } json, HeadCommit: { } head }
        && PullRequestSnapshot.FromJson(json).State == "OPEN"
            ? head
            : null;

    private bool HasOpenReview(Guid featureId) =>
        db.AgentRuns.Any(r => r.FeatureId == featureId && r.Kind == AgentRunKind.Review && r.EndedAt == null);
}
