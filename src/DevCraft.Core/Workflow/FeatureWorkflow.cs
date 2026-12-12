using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Core.Workflow;

/// <summary>Feature status rules (CL-020, CL-028, CL-032, AU-4, AU-26). Each call saves its changes.</summary>
public sealed class FeatureWorkflow(DevCraftDbContext db, IClock clock)
{
    private readonly WorkItemWorkflow _workItems = new(db, clock);

    /// <summary>The warning shown when a Feature is completed with an open pull request; shared by both completion paths.</summary>
    public const string PullRequestNotMerged = "The pull request is not merged.";

    public WorkflowResult Advance(Guid featureId, LogAuthor author, string? content)
    {
        var feature = Load(featureId);
        if (feature is null)
        {
            return WorkflowResult.Fail("Feature not found.");
        }

        var next = FeatureLifecycle.NextAfter(feature.Status);
        if (next is null)
        {
            return WorkflowResult.Fail(feature.Status == FeatureStatus.Implementation
                ? "Implementation completes through pull request creation."
                : $"A Feature in {feature.Status} cannot be advanced.");
        }

        AddLog(feature, LogType.Complete, feature.Status, content, author);
        SetStatus(feature, next.Value);
        if (next == FeatureStatus.Implementation)
        {
            feature.Iteration = 1; // WI-132 R3.1: the first implementation (A2: only Advance enters Implementation)
        }

        ResolutionBudget.Reset(feature);
        Save(feature);
        return WorkflowResult.Success;
    }

    /// <summary>Moves an Implementation Feature to Approval once its pull request exists (AU-10, AU-24).</summary>
    public WorkflowResult MoveToApproval(Guid featureId, string pullRequestUrl, LogAuthor author)
    {
        var feature = Load(featureId);
        if (feature is null || feature.Status != FeatureStatus.Implementation)
        {
            return WorkflowResult.Fail("Only an Implementation Feature can move to Approval.");
        }

        feature.PullRequestUrl = pullRequestUrl;
        AddLog(feature, LogType.Complete, FeatureStatus.Implementation, $"Pull request: {pullRequestUrl}", author);
        SetStatus(feature, FeatureStatus.Approval);
        ResolutionBudget.Reset(feature);
        Save(feature);
        return WorkflowResult.Success;
    }

    /// <summary>
    /// A local-only Feature reaches Approval with no pull request (WI-143 R7.2): the log says why, and names the branch
    /// and base the review and Merge Locally use.
    /// </summary>
    public WorkflowResult MoveToApprovalLocal(Guid featureId, string branch, string baseBranch, LogAuthor author)
    {
        var feature = Load(featureId);
        if (feature is null || feature.Status != FeatureStatus.Implementation)
        {
            return WorkflowResult.Fail("Only an Implementation Feature can move to Approval.");
        }

        AddLog(feature, LogType.Complete, FeatureStatus.Implementation,
            $"{Automation.LocalOnlyText.PrNotRequired}. Branch {branch} is reviewed against {baseBranch} and merged locally.", author);
        SetStatus(feature, FeatureStatus.Approval);
        ResolutionBudget.Reset(feature);
        Save(feature);
        return WorkflowResult.Success;
    }

    public WorkflowResult Block(Guid featureId, LogAuthor author, string comment)
    {
        var feature = Load(featureId);
        if (feature is null)
        {
            return WorkflowResult.Fail("Feature not found.");
        }

        if (!FeatureLifecycle.IsOpen(feature.Status) || feature.Status == FeatureStatus.Blocked)
        {
            return WorkflowResult.Fail($"A Feature in {feature.Status} cannot be blocked.");
        }

        AddLog(feature, LogType.Block, feature.Status, comment, author);
        AutoMerge.MergeStateStore.LeaveApproval(db, feature.Id, merged: false, byDevCraft: false);
        SetStatus(feature, FeatureStatus.Blocked);
        Save(feature);
        return WorkflowResult.Success;
    }

    /// <summary>Adds a comment entry without changing status.</summary>
    public WorkflowResult Comment(Guid featureId, LogAuthor author, string content)
    {
        var feature = Load(featureId);
        if (feature is null)
        {
            return WorkflowResult.Fail("Feature not found.");
        }

        AddLog(feature, LogType.Comment, feature.Status, content, author);
        db.SaveChanges();
        return WorkflowResult.Success;
    }

    /// <summary>
    /// Returns a blocked Feature to the status recorded on its latest Block entry (CL-028). Agent and operator alike: it
    /// clears a run request that was never consumed, so it never carries over to the step (WI-133 PD9), and it never
    /// resets the resolution count (PD10); the operator's Unblock resets it in <c>FeatureOperations</c>.
    /// </summary>
    public WorkflowResult Unblock(Guid featureId, string? comment, LogAuthor? author = null)
    {
        var feature = Load(featureId);
        if (feature is null || feature.Status != FeatureStatus.Blocked)
        {
            return WorkflowResult.Fail("Only a blocked Feature can be unblocked.");
        }

        var block = LatestBlock(feature.Id);
        if (block is null)
        {
            return WorkflowResult.Fail("No block entry was found in the Feature log.");
        }

        if (!string.IsNullOrWhiteSpace(comment))
        {
            AddLog(feature, LogType.Comment, FeatureStatus.Blocked, comment, author ?? LogAuthor.Operator);
        }

        SetStatus(feature, block.Status);
        feature.RunRequested = false;
        Save(feature);
        return WorkflowResult.Success;
    }

    /// <summary>
    /// The Run rule (UI-9, UI-16): only an idle, open Feature outside Approval waits for the operator's Run. Changes
    /// nothing; the caller sets the run request.
    /// </summary>
    /// <param name="reviewsOnly">A Manager directive: in Approval it may only relaunch reviews (WI-145 R40).</param>
    public WorkflowResult CanRun(Guid featureId, bool reviewsOnly = false)
    {
        var feature = Load(featureId);
        if (feature is null)
        {
            return WorkflowResult.Fail("Feature not found.");
        }

        return feature.IsActive || !FeatureLifecycle.IsOpen(feature.Status)
                                || (feature.Status == FeatureStatus.Approval && !ApprovalRun.Offered(db, feature, reviewsOnly))
            ? WorkflowResult.Fail("This Feature is not waiting for the operator.")
            : WorkflowResult.Success;
    }

    /// <summary>
    /// Run on a Feature in Approval (WI-145 R49): records which reviews run again and asks the loop to relaunch them, clears a
    /// stopped merge unless <paramref name="reviewsOnly"/>, and has the current state read again at once. The caller checked
    /// <see cref="CanRun"/>.
    /// </summary>
    public void RequestApprovalRun(Feature feature, LogAuthor author, bool reviewsOnly = false)
    {
        if (ApprovalRun.Reviewers(db, feature) is { Count: > 0 } names)
        {
            AddLog(feature, LogType.Comment, FeatureStatus.Approval, IncompleteReviews.RetryText(names), author);
            feature.RunRequested = true;
        }

        if (AutoMerge.MergeStateStore.Find(db, feature.Id) is { } state)
        {
            if (!reviewsOnly && ApprovalRun.MergeStopped(db, feature))
            {
                AddLog(feature, LogType.Comment, FeatureStatus.Approval, "The operator asked DevCraft to try the automatic merge again.", author, systemResolved: true);
                AutoMerge.MergeStateStore.ClearStop(state);
            }

            state.NextPollAt = null;
        }

        db.SaveChanges();
    }

    public FeatureLog? LatestBlock(Guid featureId) =>
        db.FeatureLogs.Where(l => l.FeatureId == featureId && l.Type == LogType.Block)
            .OrderByDescending(l => l.LogDate)
            .FirstOrDefault();

    /// <param name="localOnly">The Feature takes the local-only path: "merged" means its branch is on the base (WI-143 TASK-059).</param>
    /// <param name="mergedByDevCraft">DevCraft asked for this merge itself (WI-145 R42).</param>
    /// <param name="note">What the log entry of a merged Feature says.</param>
    public WorkflowResult CompleteFromApproval(Guid featureId, bool pullRequestMerged, bool confirmed, LogAuthor? author = null, bool localOnly = false,
        bool mergedByDevCraft = false, string? note = null)
    {
        var feature = Load(featureId);
        if (feature is null || feature.Status != FeatureStatus.Approval)
        {
            return WorkflowResult.Fail("Only a Feature in Approval can be completed.");
        }

        if (!pullRequestMerged && !confirmed)
        {
            return localOnly
                ? WorkflowResult.NeedsConfirmation($"{Git.LocalMergeText.BranchNotMerged} Complete anyway?", ConfirmationReasons.LocalBranchNotMerged)
                : WorkflowResult.NeedsConfirmation($"{PullRequestNotMerged} Complete anyway?", ConfirmationReasons.PullRequestNotMerged);
        }

        var by = author ?? LogAuthor.Operator;
        var unmerged = localOnly ? "Completed with the branch not merged locally." : "Completed with an unmerged pull request.";
        AddLog(feature, LogType.Complete, FeatureStatus.Approval, pullRequestMerged ? note : unmerged, by);
        // The merge status and its evidence stay readable after a merge (WI-145 R42).
        AutoMerge.MergeStateStore.LeaveApproval(db, feature.Id, pullRequestMerged, mergedByDevCraft);
        SetStatus(feature, FeatureStatus.Complete);
        feature.CompleteDate = clock.UtcNow;
        MarkCopyForCleanup(feature);
        Save(feature);
        return WorkflowResult.Success;
    }

    /// <summary>
    /// The operator moves an Implementation Feature to Approval or Complete by hand (Req 23-24). Every unconfirmed call only
    /// answers with a confirmation listing what applies (D18); a confirmed call logs the move, sets the status (and for
    /// Complete the complete date and copy cleanup) and rolls the Work Item up. It never creates or merges a pull request.
    /// The caller stops runs and clears the run request first.
    /// </summary>
    public WorkflowResult ManualMove(Guid featureId, FeatureStatus target, bool pullRequestMerged, bool hasActiveRunOrRequest, bool confirmed, LogAuthor? author = null)
    {
        var feature = Load(featureId);
        if (feature is null)
        {
            return WorkflowResult.Fail("Feature not found.");
        }

        if (feature.Status != FeatureStatus.Implementation)
        {
            return WorkflowResult.Fail($"Only an Implementation Feature can be moved to Approval or Complete; {feature.Name} is in {feature.Status}.");
        }

        if (target is not (FeatureStatus.Approval or FeatureStatus.Complete))
        {
            return WorkflowResult.Fail($"A Feature in Implementation can be moved only to Approval or Complete, not {target}.");
        }

        if (!confirmed)
        {
            var reasons = new List<string> { $"Move {feature.Name} from Implementation to {target}?" };
            var flags = ConfirmationReasons.MoveItself;
            if (hasActiveRunOrRequest)
            {
                reasons.Add("An agent is running or a run is requested; it will be stopped.");
                flags |= ConfirmationReasons.StopsRun;
            }

            var hasPullRequest = !string.IsNullOrWhiteSpace(feature.PullRequestUrl);
            if (target == FeatureStatus.Complete)
            {
                reasons.Add("This skips Approval.");
                flags |= ConfirmationReasons.SkipsApproval;
                if (!hasPullRequest)
                {
                    reasons.Add("No pull request exists; unpushed commits will keep the copy from being recycled.");
                    flags |= ConfirmationReasons.PullRequestMissing;
                }
                else if (!pullRequestMerged)
                {
                    reasons.Add(PullRequestNotMerged);
                    flags |= ConfirmationReasons.PullRequestNotMerged;
                }
            }
            else if (!hasPullRequest)
            {
                reasons.Add("No pull request will be created; if the Feature is later returned to Implementation, DevCraft will create the pending pull request.");
                flags |= ConfirmationReasons.PullRequestMissing;
            }

            return WorkflowResult.NeedsConfirmation(string.Join(" ", reasons), flags);
        }

        var by = author ?? LogAuthor.Operator;
        AddLog(feature, LogType.Complete, FeatureStatus.Implementation, $"Moved from Implementation to {target} by {by.DisplayName}.", by);
        SetStatus(feature, target);
        ResolutionBudget.Reset(feature);
        if (target == FeatureStatus.Complete)
        {
            feature.CompleteDate = clock.UtcNow;
            MarkCopyForCleanup(feature);
        }

        Save(feature);
        return WorkflowResult.Success;
    }

    public WorkflowResult ReturnToImplementation(Guid featureId, string comment, LogAuthor? author = null)
    {
        var feature = Load(featureId);
        if (feature is null || feature.Status != FeatureStatus.Approval)
        {
            return WorkflowResult.Fail("Only a Feature in Approval can be returned to Implementation.");
        }

        if (string.IsNullOrWhiteSpace(comment))
        {
            return WorkflowResult.Fail("A comment is required.");
        }

        // WI-132 R3.1, D8: each return starts the next iteration, and the return instruction belongs to it. An unknown
        // (legacy) iteration stays unknown rather than being guessed.
        if (feature.Iteration is { } iteration)
        {
            feature.Iteration = iteration + 1;
        }

        AddLog(feature, LogType.Comment, FeatureStatus.Approval, comment, author ?? LogAuthor.Operator);
        AutoMerge.MergeStateStore.LeaveApproval(db, feature.Id, merged: false, byDevCraft: false);
        SetStatus(feature, FeatureStatus.Implementation);
        ResolutionBudget.Reset(feature);
        Save(feature);
        return WorkflowResult.Success;
    }

    public WorkflowResult Cancel(Guid featureId)
    {
        var feature = Load(featureId);
        if (feature is null || !FeatureLifecycle.IsOpen(feature.Status))
        {
            return WorkflowResult.Fail("Only an open Feature can be canceled.");
        }

        CancelLoaded(feature);
        Save(feature);
        return WorkflowResult.Success;
    }

    internal void CancelLoaded(Feature feature)
    {
        AddLog(feature, LogType.Comment, feature.Status, "Canceled by the operator.", LogAuthor.Operator, systemResolved: true);
        AutoMerge.MergeStateStore.LeaveApproval(db, feature.Id, merged: false, byDevCraft: false);
        SetStatus(feature, FeatureStatus.Canceled);
        feature.IsActive = false;
        feature.RunRequested = false;
    }

    /// <summary>
    /// Adds a log entry whose date is strictly after the Feature's previous entry, so order is stable. Dates are kept to
    /// whole microseconds, the precision every provider stores (WI-132 TASK-060). The entry records the Feature's
    /// iteration. <paramref name="systemResolved"/> marks one of DevCraft's own status notices as resolved when written
    /// (WI-132 D1); the call site decides, never the text, and a Block can never be one (A4).
    /// </summary>
    public FeatureLog AddLog(Feature feature, LogType type, FeatureStatus status, string? content, LogAuthor author, bool systemResolved = false)
    {
        if (systemResolved && type != LogType.Comment)
        {
            throw new ArgumentException("Only a Comment notice can be resolved when written.", nameof(systemResolved));
        }

        var now = Microseconds(clock.UtcNow);
        var last = db.FeatureLogs.Local.Where(l => l.FeatureId == feature.Id).Select(l => l.LogDate)
            .Concat(db.FeatureLogs.Where(l => l.FeatureId == feature.Id).Select(l => l.LogDate))
            .Max();
        if (last is not null && now <= last.Value)
        {
            now = Microseconds(last.Value).AddTicks(TimeSpan.TicksPerMicrosecond);
        }

        var log = new FeatureLog
        {
            FeatureId = feature.Id,
            Type = type,
            Status = status,
            Content = content,
            LogDate = now,
            AgentId = author.AgentId,
            ReviewAgentId = author.ReviewAgentId,
            AgentProcessId = author.ProcessId,
            // WI-128 R33: the one place a log entry is built, so remote input is always marked.
            Origin = author.Origin,
            Iteration = feature.Iteration,
        };
        if (systemResolved)
        {
            log.ResolvedAt = now;
            log.ResolvedBy = LogResolution.DevCraft;
            log.ResolutionNote = LogResolution.SystemNote;
        }

        db.FeatureLogs.Add(log);
        return log;
    }

    private static DateTime Microseconds(DateTime value) =>
        new(value.Ticks - (value.Ticks % TimeSpan.TicksPerMicrosecond), value.Kind);

    /// <summary>
    /// Marks the completing Feature's copy for recycling (D5), unless another open Feature still uses that copy: the last
    /// one to complete marks it (D15). Saved with the status change.
    /// </summary>
    private void MarkCopyForCleanup(Feature feature)
    {
        if (feature.RepoId is not Guid repoId)
        {
            return;
        }

        var shared = db.Features.Any(f => f.Id != feature.Id && f.RepoId == repoId
                                          && f.Status != FeatureStatus.Complete && f.Status != FeatureStatus.Canceled);
        if (shared)
        {
            return;
        }

        var repo = db.Repos.Single(r => r.Id == repoId);
        Automation.RepoCleanup.MarkPending(repo, feature.Id, clock.UtcNow);
    }

    private void SetStatus(Feature feature, FeatureStatus status)
    {
        feature.Status = status;
        feature.StatusChangedAt = clock.UtcNow;
    }

    /// <summary>
    /// Records that <paramref name="logId"/> has been handled (WI-132 R3.8). A note is required. Resolving an entry that
    /// is already resolved changes nothing, so a retried call keeps the first resolution.
    /// </summary>
    public WorkflowResult Resolve(Guid featureId, Guid logId, string resolver, Guid? runId, string? note)
    {
        if (string.IsNullOrWhiteSpace(note))
        {
            return WorkflowResult.Fail("A resolution note is required: say what handled the entry.");
        }

        var log = db.FeatureLogs.FirstOrDefault(l => l.Id == logId && l.FeatureId == featureId);
        if (log is null)
        {
            return WorkflowResult.Fail("Log entry not found on this Feature.");
        }

        if (log.ResolvedAt is not null)
        {
            return WorkflowResult.Success;
        }

        log.ResolvedAt = clock.UtcNow;
        log.ResolvedBy = resolver;
        log.ResolvedByRunId = runId;
        log.ResolutionNote = note.Trim();
        db.SaveChanges();
        return WorkflowResult.Success;
    }

    /// <summary>
    /// Makes a resolved entry required again (WI-132 R3.8): clears the resolution and appends it, with who reopened it
    /// and when, to the entry's resolution history; <paramref name="runId"/> is the reopening run, null for the operator.
    /// Reopening an unresolved entry changes nothing.
    /// </summary>
    public WorkflowResult Reopen(Guid featureId, Guid logId, string actor, Guid? runId = null)
    {
        var log = db.FeatureLogs.FirstOrDefault(l => l.Id == logId && l.FeatureId == featureId);
        if (log is null)
        {
            return WorkflowResult.Fail("Log entry not found on this Feature.");
        }

        if (log.ResolvedAt is null)
        {
            return WorkflowResult.Success;
        }

        var history = string.IsNullOrEmpty(log.ResolutionHistory)
            ? new System.Text.Json.Nodes.JsonArray()
            : System.Text.Json.Nodes.JsonNode.Parse(log.ResolutionHistory)!.AsArray();
        history.Add(new System.Text.Json.Nodes.JsonObject
        {
            ["resolvedAt"] = log.ResolvedAt,
            ["resolvedBy"] = log.ResolvedBy,
            ["resolvedByRunId"] = log.ResolvedByRunId,
            ["note"] = log.ResolutionNote,
            ["reopenedAt"] = clock.UtcNow,
            ["reopenedBy"] = actor,
            ["reopenedByRunId"] = runId,
        });
        log.ResolutionHistory = history.ToJsonString();
        log.ResolvedAt = null;
        log.ResolvedBy = null;
        log.ResolvedByRunId = null;
        log.ResolutionNote = null;
        db.SaveChanges();
        return WorkflowResult.Success;
    }

    private Feature? Load(Guid id) => db.Features.FirstOrDefault(f => f.Id == id);

    private void Save(Feature feature)
    {
        db.SaveChanges();
        _workItems.RollUp(feature.WorkItemId);
    }
}
