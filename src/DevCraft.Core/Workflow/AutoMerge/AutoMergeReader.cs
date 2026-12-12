using DevCraft.Core.Automation;
using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using DevCraft.Core.Git;

namespace DevCraft.Core.Workflow.AutoMerge;

/// <summary>
/// Collects the input of <see cref="AutoMergeEvaluator"/> from stored data, the live switches and local Git (WI-145 R6, R7).
/// It never starts <c>gh</c>: GitHub's side is the last poll. The Feature's Project and Repo with its group must be loaded.
/// </summary>
public sealed class AutoMergeReader(DevCraftDbContext db, AutomationOptions options, IGitInspector git, ILocalGit localGit, IAutoMergeSwitch master)
{
    private readonly LocalReviewReader _local = new(options, git, localGit);

    public AutoMergeDecision Decide(Feature feature) => AutoMergeEvaluator.Evaluate(Read(feature));

    public AutoMergeInput Read(Feature feature)
    {
        var state = MergeStateStore.Find(db, feature.Id);
        var local = feature.PullRequestUrl is null ? _local.Of(feature) : null;
        var head = local?.Tip ?? state?.HeadCommit;
        return new AutoMergeInput(
            feature.Project.AutoMerge,
            master.Enabled,
            feature.Status,
            ReviewerStates.For(db, feature, head),
            Evidence: null,
            RequestAt(state, head),
            state?.RequestError,
            new AutoMergeHolds(db, options, git).For(feature, localOnly: local is not null));
    }

    /// <summary>A request counts only for the head it named; a new head starts clean (R26).</summary>
    private static MergeRequestOutcome? RequestAt(FeatureMergeState? state, string? head) =>
        state is { RequestOutcome: { } outcome } && state.ExpectedHead == head ? outcome : null;
}
