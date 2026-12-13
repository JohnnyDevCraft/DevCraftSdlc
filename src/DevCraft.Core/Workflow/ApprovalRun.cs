using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using DevCraft.Core.Workflow.AutoMerge;

namespace DevCraft.Core.Workflow;

/// <summary>
/// What Run does for a Feature in Approval, in one place (WI-145 R49): relaunch each reviewer that did not approve the
/// current head, and clear a stopped merge. A Manager directive does the first only (R40).
/// </summary>
public static class ApprovalRun
{
    public static bool Offered(DevCraftDbContext db, Feature feature, bool reviewsOnly = false) =>
        feature is { Status: FeatureStatus.Approval, IsActive: false, RunRequested: false }
        && !db.AgentRuns.Any(r => r.FeatureId == feature.Id && r.EndedAt == null)
        && (Reviewers(db, feature).Count > 0 || (!reviewsOnly && MergeStopped(db, feature)));

    /// <summary>The reviewers to relaunch, by name.</summary>
    public static IReadOnlyList<string> Reviewers(DevCraftDbContext db, Feature feature)
    {
        var head = feature.PullRequestUrl is null ? null : MergeStateStore.Find(db, feature.Id)?.HeadCommit;
        return IncompleteReviews.Names(db, feature, head);
    }

    /// <summary>A refused request, an unknown outcome or a failed validation: DevCraft does not try again by itself.</summary>
    public static bool MergeStopped(DevCraftDbContext db, Feature feature) =>
        MergeStateStore.Find(db, feature.Id) is { RequestOutcome: MergeRequestOutcome.Refused or MergeRequestOutcome.Unknown }
        || ValidationRuns.Failed(db, feature) is not null;

    /// <summary>Lets DevCraft try again. The caller saves.</summary>
    public static void ClearStop(DevCraftDbContext db, Feature feature)
    {
        if (MergeStateStore.Find(db, feature.Id) is { } state)
        {
            MergeStateStore.ClearStop(state);
        }

        if (ValidationRuns.Failed(db, feature) is { } failed)
        {
            failed.Run.Payload = (failed.Payload with { Retried = true }).ToJson();
        }
    }
}
