using DevCraft.Core.Domain;
using DevCraft.Core.Git;
using DevCraft.Core.Logging;
using DevCraft.Core.Workflow;
using DevCraft.Core.Workflow.AutoMerge;
using Microsoft.Extensions.Logging;

namespace DevCraft.Core.Automation;

/// <summary>
/// Local-only Features after their reviews (WI-145 R32 to R39): one Build &amp; Test run per branch tip and base tip, DevCraft's
/// decision about it, and the merge through <see cref="LocalMerge"/>. Nothing here uses <c>gh</c>, a remote or a push.
/// </summary>
public sealed partial class AutomationEngine
{
    private void AddValidationCandidates(List<(DateTime, Guid?, Func<bool>)> candidates)
    {
        foreach (var feature in LocalApprovals())
        {
            if (LocalReviewOf(feature) is not { } local || db.AgentRuns.Any(r => r.FeatureId == feature.Id && r.EndedAt == null))
            {
                continue;
            }

            var reviewers = ReviewerStates.For(db, feature, local.Tip);
            if (reviewers.Count == 0 || reviewers.Any(r => r.Result != ReviewerResult.Approved)
                || new LocalEvidence(db, options, _local).Of(feature, local).Reasons is not [var reason] || reason != AutoMergeReasons.ValidationWaits)
            {
                continue;
            }

            candidates.Add((feature.StatusChangedAt, feature.Id, () => LaunchValidation(feature, local)));
        }
    }

    private IEnumerable<Feature> LocalApprovals() => ApprovalFeatures().Where(f => f.PullRequestUrl is null && f.Repo is not null && f.Branch is not null);

    private bool LaunchValidation(Feature feature, LocalReview local)
    {
        var copy = WorkingCopyAllocator.PathOf(feature.Repo!);
        if (AgentSelector.BuildTest(db, feature.ProjectId, options.BuiltInAgents) is not { } agent
            || _local.Tip(copy, local.BaseBranch) is not { } baseTip
            || _local.MergePreview(copy, baseTip, local.Tip) is not { Clean: true, Tree: { } tree })
        {
            return false;
        }

        var run = new AgentRun
        {
            Kind = AgentRunKind.BuildTest, FeatureId = feature.Id, AgentId = agent.Agent?.Id, Status = FeatureStatus.Approval, StartedAt = clock.UtcNow,
        };
        var payload = new ValidationPayload(local.FeatureBranch, local.Tip, local.BaseBranch, baseTip, tree, copy, copy, local.Tip);

        // The copy itself is the merged result only when it stands clean on the tip and the base is already in it (R36).
        if (!_local.IsAncestor(copy, baseTip, local.Tip) || _local.Tip(copy, "HEAD") != local.Tip || !_local.IsClean(copy))
        {
            var folder = Path.Combine(Path.GetFullPath(options.ValidationFolder), run.Id.ToString("N"));
            Directory.CreateDirectory(options.ValidationFolder);
            var added = _local.AddMergedWorktree(copy, folder, tree, baseTip, local.Tip);
            payload = payload with { Folder = folder, FolderHead = _local.Tip(folder, "HEAD") ?? "" };
            if (!added.Ok || payload.FolderHead.Length == 0)
            {
                // Stored as a run, so it is shown and not tried again on every pass.
                (run.EndedAt, run.Outcome, run.EndReason) = (clock.UtcNow, AgentRunOutcome.Failed, AgentRunEndReason.LaunchFailed);
                run.Payload = (payload with { Passed = false, Reason = "The folder for Build & Test could not be made: " + added.Output }).ToJson();
                db.AgentRuns.Add(run);
                db.SaveChanges();
                return false;
            }
        }

        run.Payload = payload.ToJson();
        // The agent starts in the Feature's copy, where earlier steps already ran: a new folder could ask whether to trust it (A6).
        var prompt = prompts.BuildValidation(feature, agent.Agent, run, copy, payload);
        return Launch(run, agent.System, agent.Model, agent.ThinkingLevel, copy, prompt, feature, new LogAuthor(agent.Agent?.Id), "Build & Test run started.");
    }

    /// <summary>
    /// Decides every Build &amp; Test run that ended, once, and removes its temporary folder (R34 to R36). A command that is still
    /// being stopped is waited for on the next pass.
    /// </summary>
    private void DecideValidations(bool startup)
    {
        foreach (var run in db.AgentRuns.Where(r => r.Kind == AgentRunKind.BuildTest && r.EndedAt != null && r.Payload!.Contains("\"passed\":null")).ToList())
        {
            if (validations?.IsRunning(run.Id) == true || ValidationPayload.Of(run) is not { } payload)
            {
                continue;
            }

            var commands = db.ValidationCommands.Where(c => c.RunId == run.Id).OrderBy(c => c.StartedAt).ToList();
            foreach (var lost in commands.Where(c => c.Result is null))
            {
                (lost.Result, lost.EndedAt) = (ValidationCommandResult.Canceled, clock.UtcNow); // the service stopped under it
            }

            var failure = run.EndReason == AgentRunEndReason.LaunchFailed
                ? "The Build & Test agent could not be started."
                : ValidationDecision.Failure(new ValidationFacts(run.Outcome, run.EndReason, payload.Outcome, commands,
                    TrackedChanges: _local.HasTrackedChanges(payload.Folder),
                    FolderMoved: _local.Tip(payload.Folder, "HEAD") != payload.FolderHead,
                    HeadChanged: _local.Tip(payload.Copy, payload.Branch) != payload.Head,
                    BaseChanged: _local.Tip(payload.Copy, payload.BaseBranch) != payload.BaseCommit,
                    ReportedTestsFailed: payload.TestsFailed));
            run.Payload = (payload with { Passed = failure is null, Reason = failure }).ToJson();
            RecordValidation(run, payload, commands, failure);
            db.SaveChanges();
            RemoveValidationFolder(run, payload);
        }

        if (startup)
        {
            RemoveLeftFolders();
            RemoveOldValidationLogs();
        }
    }

    private void RecordValidation(AgentRun run, ValidationPayload payload, List<ValidationCommand> commands, string? failure)
    {
        var feature = db.Features.Single(f => f.Id == run.FeatureId);
        if (feature.Status != FeatureStatus.Approval)
        {
            return;
        }

        if (failure is null)
        {
            var state = _mergeStates.StateOf(feature);
            (state.ValidatedHead, state.ValidatedBase, state.ValidatedTree) = (payload.Head, payload.BaseCommit, payload.Tree);
            MergeStateStore.ClearStop(state);
        }

        // A failure stays open: whoever continues the work must read it.
        _features.AddLog(feature, LogType.Comment, FeatureStatus.Approval, ValidationText.Of(payload, commands, failure), LogAuthor.DevCraft, systemResolved: failure is null);
    }

    private void RemoveValidationFolder(AgentRun run, ValidationPayload payload)
    {
        // Only the folder DevCraft made for this very run.
        if (!payload.Temporary || Path.GetFileName(payload.Folder) != run.Id.ToString("N") || !Directory.Exists(payload.Folder))
        {
            return;
        }

        var removed = _local.RemoveWorktree(payload.Copy, payload.Folder);
        if (!removed.Ok)
        {
            _log.Log(LogLevel.Warning, "AutoMerge", "validation", $"The folder {payload.Folder} could not be removed: {removed.Output}", relatedIds: RunIds(run));
        }
    }

    /// <summary>Folders of runs that ended before the service stopped (R36).</summary>
    private void RemoveLeftFolders()
    {
        foreach (var folder in Folders(options.ValidationFolder))
        {
            if (Guid.TryParseExact(Path.GetFileName(folder), "N", out var id)
                && db.AgentRuns.FirstOrDefault(r => r.Id == id && r.EndedAt != null) is { } run && ValidationPayload.Of(run) is { } payload)
            {
                RemoveValidationFolder(run, payload);
            }
        }
    }

    private void RemoveOldValidationLogs()
    {
        var oldest = DateTime.UtcNow.AddDays(-options.LogRetentionDays);
        foreach (var folder in Folders(options.ValidationLogFolder).Where(f => Directory.GetLastWriteTimeUtc(f) < oldest))
        {
            if (Try(() => Directory.Delete(folder, recursive: true)) is { } error)
            {
                _log.Log(LogLevel.Warning, "AutoMerge", "validation", $"The old logs in {folder} could not be removed: {error.Message}");
            }
        }
    }

    private static string[] Folders(string root) => Directory.Exists(root) ? Directory.GetDirectories(root) : [];

    /// <summary>
    /// The only automatic caller of <see cref="LocalMerge"/> (R38, TASK-511). Each Feature is decided again right before its merge,
    /// so after one merge the others on that base need a new validation. A merge DevCraft made and could not record before the
    /// service stopped is recorded first, with the switches on or off.
    /// </summary>
    private void MergeLocalOnly(TickReport report)
    {
        foreach (var feature in LocalApprovals().ToList())
        {
            if (options.Stopping || LocalReviewOf(feature) is not { } local)
            {
                continue;
            }

            var merge = new LocalMerge(db, _local, clock, options.BaseBranch, LogAuthor.DevCraft);
            LocalMergeOutcome outcome;
            if (merge.InterruptedByDevCraft(feature))
            {
                outcome = merge.Merge(feature.Id, confirmed: true, local.Tip);
            }
            else if (_merges.Decide(feature).Status == AutoMergeStatus.Ready
                     && _local.Tip(WorkingCopyAllocator.PathOf(feature.Repo!), local.BaseBranch) is { } baseTip
                     && ValidationRuns.At(db, feature, local.Tip, baseTip) is { Payload: { Passed: true } validated })
            {
                outcome = merge.Merge(feature.Id, confirmed: true, validated.Head, validated.Tree);
            }
            else
            {
                continue;
            }

            var merged = outcome.Kind == LocalMergeOutcomeKind.Merged;
            _log.Log(merged ? LogLevel.Information : LogLevel.Warning, "AutoMerge", "local-merge", $"{feature.Name}: {outcome.Message}",
                relatedIds: new Dictionary<string, string> { ["featureId"] = feature.Id.ToString() });
            if (merged)
            {
                report.WakeAfter = TimeSpan.FromSeconds(1); // the copy can be released now
                continue;
            }

            // Not repeated for this commit until the base moves and validates again, or the operator presses Run (R26).
            var state = _mergeStates.StateOf(feature);
            (state.ExpectedHead, state.RequestedAt, state.RequestOutcome, state.RequestError) = (local.Tip, clock.UtcNow, MergeRequestOutcome.Refused, outcome.Message);
            _mergeStates.Record(feature, _merges.Decide(feature));
        }
    }
}
