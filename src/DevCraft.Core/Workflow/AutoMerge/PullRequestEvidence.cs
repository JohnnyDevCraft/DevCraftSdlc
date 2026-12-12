using DevCraft.Core.Automation;
using DevCraft.Core.Domain;

namespace DevCraft.Core.Workflow.AutoMerge;

/// <summary>Turns the stored read of a pull request into merge evidence (WI-145 R13 to R22). It never reads GitHub.</summary>
public static class PullRequestEvidence
{
    /// <summary>How long a head must stand before it is merged, so late checks can still appear (R19, P8).</summary>
    public static readonly TimeSpan HeadAge = TimeSpan.FromSeconds(60);

    public static MergeEvidence? Of(Feature feature, FeatureMergeState? state, string? expectedBase, DateTime now)
    {
        if (PullRequestLocation.Parse(feature.PullRequestUrl) is null)
        {
            return Missing(null, PullRequestReasons.NotGitHub);
        }

        // The last read failed: what was known before is not trusted for a merge.
        if (state?.PollError is { } error)
        {
            return Missing(state.HeadCommit, PullRequestReasons.ReadFailed(error,
                needsPerson: error is PullRequestMonitor.NotSignedInText or PullRequestMonitor.NotFoundText));
        }

        if (state?.Snapshot is null)
        {
            return null;
        }

        var snapshot = PullRequestSnapshot.FromJson(state.Snapshot);
        var reasons = PullRequestConditions.Check(snapshot, feature.Branch, expectedBase);
        if (reasons.Count == 0 && !Settled(state, snapshot, now))
        {
            reasons = [PullRequestReasons.Settling];
        }

        return new MergeEvidence(snapshot.HeadCommit, reasons.Count == 0, reasons);
    }

    private static bool Settled(FeatureMergeState state, PullRequestSnapshot snapshot, DateTime now) =>
        state.HeadSeenAt is { } seen && now - seen >= HeadAge && state.PreviousChecks == snapshot.CheckNames();

    private static MergeEvidence Missing(string? head, AutoMergeReason reason) => new(head, false, [reason]);
}
