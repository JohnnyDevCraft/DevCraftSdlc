using DevCraft.Core.Domain;
using DevCraft.Core.Workflow;
using DevCraft.Core.Workflow.AutoMerge;

namespace DevCraft.Core.Automation;

/// <summary>Picking and applying pull request reads under the lock (WI-145 R12, R13, R19, R27, R28).</summary>
public sealed partial class AutomationEngine
{
    /// <summary>
    /// The pull requests in Approval whose next read is due, whatever the switches say: a merge by a person must complete the
    /// Feature too.
    /// </summary>
    public IReadOnlyList<PullRequestPoll> DuePolls()
    {
        if (options.Stopping)
        {
            return [];
        }

        var now = clock.UtcNow;
        return ApprovalFeatures()
            .Where(f => MergeStateStore.Find(db, f.Id)?.NextPollAt is not { } at || at <= now)
            .Select(f => PullRequestLocation.Parse(f.PullRequestUrl) is { } location
                ? new PullRequestPoll(f.Id, f.PullRequestUrl!, location, f.Branch ?? "HEAD")
                : null)
            .OfType<PullRequestPoll>()
            .ToList();
    }

    /// <summary>How long until the next read; null when there is nothing to read.</summary>
    public TimeSpan? NextPollIn()
    {
        var polled = ApprovalFeatures().Where(f => PullRequestLocation.Parse(f.PullRequestUrl) is not null)
            .Select(f => MergeStateStore.Find(db, f.Id)?.NextPollAt)
            .ToList();
        if (polled.Count == 0)
        {
            return null;
        }

        var next = polled.Min(at => at ?? DateTime.MinValue) - clock.UtcNow;
        return next < TimeSpan.Zero ? TimeSpan.Zero : next;
    }

    /// <summary>After a restart nothing that was read before is trusted: everything is due (R39).</summary>
    private void MakeAllPollsDue()
    {
        foreach (var state in db.FeatureMergeStates.Where(s => s.NextPollAt != null).ToList())
        {
            state.NextPollAt = null;
        }
    }

    /// <summary>
    /// Stores one read, or its failure, and decides again. A read for a Feature that left Approval or has another pull
    /// request by now is dropped. True when something changed that a pass should act on.
    /// </summary>
    public bool ApplyPoll(PullRequestPoll poll, PullRequestRead read)
    {
        var feature = ApprovalFeatures().FirstOrDefault(f => f.Id == poll.FeatureId && f.PullRequestUrl == poll.Url);
        if (feature is null)
        {
            return false;
        }

        var state = _mergeStates.StateOf(feature);
        if (read.Snapshot is not { } snapshot)
        {
            state.FailureCount = state.PollError is null ? 1 : state.FailureCount + 1;
            state.PollError = read.Error;
            state.NextPollAt = clock.UtcNow + PollSchedule.AfterFailure(read, state.FailureCount, clock.UtcNow);
            return _mergeStates.Record(feature, _merges.Decide(feature));
        }

        var newHead = Store(state, snapshot);
        if (snapshot.State == "MERGED" && (snapshot.BranchTip is null || snapshot.BranchTip == snapshot.HeadCommit))
        {
            CompleteMerged(feature, state, snapshot);
            return true;
        }

        db.SaveChanges();
        var decision = _merges.Decide(feature);
        state.NextPollAt = clock.UtcNow + PollSchedule.AfterRead(MergeableUnknown(snapshot), state.FailureCount, decision.Reasons);
        return _mergeStates.Record(feature, decision) || newHead;
    }

    private static bool MergeableUnknown(PullRequestSnapshot snapshot) => snapshot is { State: "OPEN", Mergeable: "UNKNOWN" or null };

    /// <summary>True for a new head: it starts clean, so its reviews, its minute and any earlier request start again (R19, R26).</summary>
    private bool Store(FeatureMergeState state, PullRequestSnapshot snapshot)
    {
        var before = state.Snapshot is null ? null : PullRequestSnapshot.FromJson(state.Snapshot);
        var newHead = state.HeadCommit != snapshot.HeadCommit;
        if (newHead)
        {
            state.HeadCommit = snapshot.HeadCommit;
            state.HeadSeenAt = clock.UtcNow;
            ForgetRequest(state);
            ClearRulesFailure(state);
        }
        else
        {
            SettleRequest(state, before, snapshot);
        }

        state.PreviousChecks = newHead ? null : before?.CheckNames();
        // Counts failed reads, or reads in a row where GitHub did not know yet whether it can merge.
        state.FailureCount = !MergeableUnknown(snapshot) ? 0 : state.PollError is null && !newHead ? state.FailureCount + 1 : 1;
        state.BaseCommit = snapshot.BaseCommit;
        state.Snapshot = snapshot.ToJson();
        state.SnapshotAt = clock.UtcNow;
        state.PollError = null;
        return newHead;
    }

    /// <summary>GitHub says it is merged: the only proof there is (R24, R28). The switches do not matter for a merge a person made.</summary>
    private void CompleteMerged(Feature feature, FeatureMergeState state, PullRequestSnapshot snapshot)
    {
        var byDevCraft = state.RequestOutcome is MergeRequestOutcome.Requested or MergeRequestOutcome.Queued or MergeRequestOutcome.Unknown
                         && state.ExpectedHead == snapshot.HeadCommit;
        if (byDevCraft)
        {
            state.RequestOutcome = MergeRequestOutcome.Merged;
        }

        // As an operator's completion does (TASK-308, Code Review finding 5): no run of a merged Feature keeps an agent slot.
        StopRuns(feature.Id, null);
        feature.RunRequested = false;
        var commit = snapshot.MergeCommit is null ? "" : $" as {snapshot.MergeCommit}";
        _features.CompleteFromApproval(feature.Id, pullRequestMerged: true, confirmed: true, LogAuthor.DevCraft, mergedByDevCraft: byDevCraft,
            note: byDevCraft
                ? $"DevCraft merged the pull request at {snapshot.HeadCommit}{commit}."
                : $"The pull request was merged on GitHub at {snapshot.HeadCommit}{commit}, not by DevCraft.");
        reviewFolders.Release(feature.Id);
    }
}
