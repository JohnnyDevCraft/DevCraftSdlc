using DevCraft.Core.Domain;
using DevCraft.Core.Logging;
using DevCraft.Core.Workflow;
using DevCraft.Core.Workflow.AutoMerge;
using Microsoft.Extensions.Logging;

namespace DevCraft.Core.Automation;

/// <summary>The parts of an automatic pull request merge that run under the lock (WI-145 R23 to R29).</summary>
public sealed partial class AutomationEngine
{
    /// <summary>How long an accepted request may stay without a visible result before its outcome counts as unknown.</summary>
    private static readonly TimeSpan RequestGrace = TimeSpan.FromMinutes(2);

    /// <summary>The longest wait between two attempts to read the branch rules.</summary>
    private static readonly TimeSpan RulesRetryCap = TimeSpan.FromMinutes(15);

    /// <summary>The pull requests that are ready by stored data, oldest first; none while another one into the same base is being merged.</summary>
    public IReadOnlyList<MergeCandidate> MergeCandidates()
    {
        if (options.Stopping)
        {
            return [];
        }

        var waiting = ApprovalFeatures()
            .Select(f => (Feature: f, Location: PullRequestLocation.Parse(f.PullRequestUrl), State: MergeStateStore.Find(db, f.Id)))
            .Where(w => w.Location is not null && w.State?.Snapshot is not null)
            .Select(w => (w.Feature, w.Location, State: w.State!, Snapshot: PullRequestSnapshot.FromJson(w.State!.Snapshot!)))
            .ToList();
        static string Key(PullRequestLocation location, string baseRef) =>
            $"{location.Host}/{location.Owner}/{location.Name}".ToLowerInvariant() + ":" + baseRef;
        var merging = waiting.Where(w => w.State.RequestOutcome == MergeRequestOutcome.Requested).Select(w => Key(w.Location!, w.Snapshot.BaseRef)).ToHashSet();
        return waiting
            .Where(w => !merging.Contains(Key(w.Location!, w.Snapshot.BaseRef)) && ReadyOrRulesDue(w.State, _merges.Decide(w.Feature)))
            .Select(w => new MergeCandidate(new PullRequestPoll(w.Feature.Id, w.Feature.PullRequestUrl!, w.Location!, w.Feature.Branch!),
                w.Snapshot.HeadCommit, w.Snapshot.BaseRef, Key(w.Location!, w.Snapshot.BaseRef)))
            .ToList();
    }

    /// <summary>Ready, or held only by rules that could not be read and are due to be tried again (Code Review finding 4).</summary>
    private bool ReadyOrRulesDue(FeatureMergeState state, AutoMergeDecision decision) =>
        decision.Status == AutoMergeStatus.Ready
        || (decision.Reasons.All(r => r.Code == PullRequestReasons.RulesUnreadableCode) && (state.RulesRetryAt ?? DateTime.MinValue) <= clock.UtcNow);

    /// <summary>Reads this one again at the next step: another merge into its base just went out (R29).</summary>
    public bool MakePollDue(Guid featureId)
    {
        if (MergeStateStore.Find(db, featureId) is not { } state)
        {
            return false;
        }

        state.NextPollAt = null;
        db.SaveChanges();
        return true;
    }

    /// <summary>
    /// The last check (R23): applies the read just made, decides again with live switches, holds, reviewers and verdicts, and
    /// saves the intent. Null when anything is missing or changed; then nothing may be sent.
    /// </summary>
    public MergeRequest? BeginMerge(MergeCandidate candidate, PullRequestRead read, BranchRules? rules)
    {
        if (options.Stopping || MergeStateStore.Find(db, candidate.Poll.FeatureId) is not { } before)
        {
            return null;
        }

        var (head, baseCommit) = (before.HeadCommit, before.BaseCommit);
        ApplyPoll(candidate.Poll, read);
        var feature = ApprovalFeatures().FirstOrDefault(f => f.Id == candidate.Poll.FeatureId);
        if (feature is null || read.Snapshot is not { } snapshot || snapshot.HeadCommit != candidate.Head
            || snapshot.HeadCommit != head || snapshot.BaseCommit != baseCommit || snapshot.BaseRef != candidate.BaseRef)
        {
            return null;
        }

        var state = _mergeStates.StateOf(feature);
        if (rules is null)
        {
            // Not a failed read of the pull request: a good read in between must not reset the backoff (Code Review finding 4).
            state.RulesFailures++;
            state.RulesError = $"the rules of the branch {candidate.BaseRef} could not be read";
            state.RulesRetryAt = clock.UtcNow + RulesRetryIn(state.RulesFailures);
            _mergeStates.Record(feature, _merges.Decide(feature));
            return null;
        }

        ClearRulesFailure(state);
        if (_merges.Decide(feature).Status != AutoMergeStatus.Ready)
        {
            _mergeStates.Record(feature, _merges.Decide(feature));
            return null;
        }

        state.ExpectedHead = snapshot.HeadCommit;
        if (rules!.Choose(snapshot) is not { } method)
        {
            state.RequestOutcome = MergeRequestOutcome.Refused;
            state.RequestError = "the repository and the rules of its base branch allow no merge method that DevCraft uses";
            _mergeStates.Record(feature, _merges.Decide(feature));
            return null;
        }

        state.RequestedAt = clock.UtcNow;
        state.RequestOutcome = MergeRequestOutcome.Requested;
        state.RequestError = null;
        state.NextPollAt = null;
        _features.AddLog(feature, LogType.Comment, FeatureStatus.Approval, MergeEvidenceText.Of(snapshot, method, ReviewerStates.For(db, feature, snapshot.HeadCommit)),
            LogAuthor.DevCraft, systemResolved: true);
        _mergeStates.Record(feature, _merges.Decide(feature));
        _log.Log(LogLevel.Information, "AutoMerge", "request", $"Asking GitHub to merge {candidate.Poll.Url} at {snapshot.HeadCommit} ({method}).");
        return new MergeRequest(candidate.Poll, snapshot.Id, snapshot.HeadCommit, method);
    }

    /// <summary>The switches and holds once more, right before the request goes out; a no takes the intent back.</summary>
    public bool ConfirmMerge(MergeRequest request)
    {
        var feature = ApprovalFeatures().FirstOrDefault(f => f.Id == request.Poll.FeatureId);
        if (feature is null)
        {
            return false;
        }

        var input = _merges.Read(feature);
        if (input is { ProjectSwitch: true, ServiceSwitch: true, Holds.Count: 0 })
        {
            return true;
        }

        ForgetRequest(_mergeStates.StateOf(feature));
        _mergeStates.Record(feature, _merges.Decide(feature));
        return false;
    }

    /// <summary>
    /// Settles a request with what GitHub shows now (R26, R27). Merged completes the Feature; a refusal or an unknown outcome
    /// stays until something changes or the operator presses Run. A failed read leaves it to the next poll.
    /// </summary>
    public bool FinishMerge(MergeRequest request, MergeSendResult sent, PullRequestRead read)
    {
        ApplyPoll(request.Poll, read);
        var feature = ApprovalFeatures().FirstOrDefault(f => f.Id == request.Poll.FeatureId);
        if (feature is null)
        {
            return true;
        }

        var state = _mergeStates.StateOf(feature);
        // GitHub's refusal is known whether or not the read after it worked (Code Review finding 6). Only an outcome that is
        // unknown needs the read, which may show that the request went through after all.
        if (state.RequestOutcome == MergeRequestOutcome.Requested && !sent.Ok && (sent.Refused || read.Snapshot is not null))
        {
            state.RequestOutcome = sent.Refused ? MergeRequestOutcome.Refused : MergeRequestOutcome.Unknown;
            state.RequestError = sent.Error;
            _log.Log(LogLevel.Warning, "AutoMerge", "request", $"The merge of {request.Poll.Url} at {request.Head} did not go through: {sent.Error}");
        }

        if (state.RequestOutcome == MergeRequestOutcome.Requested)
        {
            state.NextPollAt = clock.UtcNow + TimeSpan.FromSeconds(10);
        }

        _mergeStates.Record(feature, _merges.Decide(feature));
        return true;
    }

    /// <summary>What a read says about an earlier request for the same head, also after a restart (R25).</summary>
    private void SettleRequest(FeatureMergeState state, PullRequestSnapshot? before, PullRequestSnapshot now)
    {
        if (state.RequestOutcome is null)
        {
            return;
        }

        if (now.State == "MERGED")
        {
            // Merged at the head DevCraft named, but the branch moved on: the Feature does not complete, so the request is
            // settled here and the reason that newer work is not merged shows (Code Review finding 3). The base is free again.
            if (now.BranchTip is not null && now.BranchTip != now.HeadCommit)
            {
                ForgetRequest(state);
            }

            return;
        }

        if (now.State != "OPEN")
        {
            ForgetRequest(state);
            return;
        }

        switch (state.RequestOutcome)
        {
            case MergeRequestOutcome.Requested or MergeRequestOutcome.Queued or MergeRequestOutcome.Unknown when now.InMergeQueue:
                state.RequestOutcome = MergeRequestOutcome.Queued;
                break;
            case MergeRequestOutcome.Requested when now.GitHubAutoMerge:
                Refuse("GitHub turned on its own auto-merge for this pull request; a person should turn it off.");
                break;
            case MergeRequestOutcome.Queued:
                Refuse("the pull request left GitHub's merge queue without a merge.");
                break;
            case MergeRequestOutcome.Requested when clock.UtcNow - state.RequestedAt >= RequestGrace:
                state.RequestOutcome = MergeRequestOutcome.Unknown;
                break;
            // The same head may be tried again once the base or a check result changed (R26).
            case MergeRequestOutcome.Refused when before is not null && !now.GitHubAutoMerge
                                                  && (before.BaseCommit != now.BaseCommit || !Results(before).SequenceEqual(Results(now))):
                ForgetRequest(state);
                break;
        }

        void Refuse(string why)
        {
            state.RequestOutcome = MergeRequestOutcome.Refused;
            state.RequestError = why;
        }

        static IEnumerable<PullRequestCheck> Results(PullRequestSnapshot pr) => pr.Checks.OrderBy(c => c.Name, StringComparer.Ordinal).ThenBy(c => c.Result);
    }

    private static void ForgetRequest(FeatureMergeState state) => MergeStateStore.ClearStop(state);

    /// <summary>One minute, doubled for each failure in a row, at most <see cref="RulesRetryCap"/>.</summary>
    private static TimeSpan RulesRetryIn(int failures) =>
        TimeSpan.FromMinutes(Math.Min(Math.Pow(2, Math.Min(failures, 10) - 1), RulesRetryCap.TotalMinutes));

    private static void ClearRulesFailure(FeatureMergeState state) => (state.RulesFailures, state.RulesError, state.RulesRetryAt) = (0, null, null);
}
