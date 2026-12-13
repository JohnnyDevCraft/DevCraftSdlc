using DevCraft.Core;
using DevCraft.Core.Automation;
using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using DevCraft.Core.Workflow;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Service.Operations;

/// <summary>
/// The operator's Feature actions, shared by the Local DevCraft API and the Manager directive executor (WI-128 TASK-034,
/// R27): the not-found check, the workflow rules, the engine lock where it is used, the pull request check, run stopping,
/// the board event and the loop trigger. Every successful action notifies the board and wakes the loop.
/// </summary>
public sealed class FeatureOperations(
    IDbContextFactory<DevCraftDbContext> factory,
    OperationRunner runner,
    PullRequestService pullRequests,
    TickCoordinator coordinator,
    EventHub events,
    AutomationOptions options,
    Core.Git.ILocalGit localGit)
{
    private const string Subject = "Feature";

    /// <summary>
    /// Merge Locally (WI-143 R10.1, A5): the operator's action only. A Manager directive is refused before anything is read;
    /// the merge runs inside the engine gate, so merges, ticks and other Feature actions run one at a time.
    /// </summary>
    public Task<MergeLocallyResult> MergeLocallyAsync(Guid featureId, bool confirmed, string? expectedCommit, OperationContext context, CancellationToken cancellationToken = default) =>
        LocalMergeAsync(featureId, context, merge => merge.Merge(featureId, confirmed, expectedCommit), cancellationToken);

    /// <summary>Re-reads the repository and records a merge made by hand (WI-143 R10.7).</summary>
    public Task<MergeLocallyResult> RecheckLocalMergeAsync(Guid featureId, OperationContext context, CancellationToken cancellationToken = default) =>
        LocalMergeAsync(featureId, context, merge => merge.Recheck(featureId), cancellationToken);

    private async Task<MergeLocallyResult> LocalMergeAsync(Guid featureId, OperationContext context, Func<Core.Git.LocalMerge, Core.Git.LocalMergeOutcome> action, CancellationToken cancellationToken)
    {
        if (context.Author.Origin == LogAuthor.ManagerOrigin)
        {
            return new MergeLocallyResult(OperationFailure.Forbidden, null, "Merge Locally is the operator's action; a Manager directive cannot merge.");
        }

        var outcome = await coordinator.WithEngineAsync((_, gated) =>
            Task.FromResult(action(new Core.Git.LocalMerge(gated, localGit, SystemClock.Instance, options.BaseBranch))), cancellationToken);
        if (outcome.Kind is Core.Git.LocalMergeOutcomeKind.Merged or Core.Git.LocalMergeOutcomeKind.MergedManually or Core.Git.LocalMergeOutcomeKind.Failed)
        {
            events.Publish("feature", featureId);
            coordinator.Trigger();
        }

        return MergeLocallyResult.From(outcome);
    }

    public async Task<OperationResult> CommentAsync(Guid featureId, string? content, OperationContext context, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(content))
        {
            return OperationResult.Invalid("Content is required.");
        }

        return await Workflow(featureId, context, (w, _) => w.Comment(featureId, context.Author, content), cancellationToken);
    }

    /// <summary>Asks the loop to run the Feature's current step (UI-9, UI-16); refused while the service stops (Spec R6.1).</summary>
    public Task<OperationResult> RunAsync(Guid featureId, OperationContext context, CancellationToken cancellationToken = default) =>
        options.Stopping
            ? Task.FromResult(new OperationResult(WorkflowResult.Fail(RunMessages.Stopping)))
            : Workflow(featureId, context, (w, db) =>
        {
            // A Manager directive relaunches reviews only; it never brings back a stopped merge (WI-145 R40).
            var reviewsOnly = context.Author.Origin == LogAuthor.ManagerOrigin;
            var allowed = w.CanRun(featureId, reviewsOnly);
            if (!allowed.Ok)
            {
                return allowed;
            }

            // An operator Run is an operator action: it allows another resolution attempt (WI-133 R5.5, C6, C7). Refused
            // with a reason, setting nothing, when the request could never be consumed.
            var feature = db.Features.Include(f => f.WorkItem).Single(f => f.Id == featureId);
            if (feature.Status == FeatureStatus.Blocked
                && BlockedState.RunRefusal(BlockedState.Facts(db, feature, options.MaxBlockResolutionAttempts)) is { } refusal)
            {
                return WorkflowResult.Fail(refusal);
            }

            if (feature.Status == FeatureStatus.Approval)
            {
                w.RequestApprovalRun(feature, context.Author, reviewsOnly);
                return allowed;
            }

            feature.RunRequested = true;
            ResolutionBudget.Reset(feature);
            db.SaveChanges();
            return allowed;
        }, cancellationToken);

    /// <summary>
    /// The operator's Unblock (UI, CLI, API, Manager directive). Inside the engine gate it stops a running resolver first,
    /// the way Complete and Move settle their runs, then unblocks (WI-133 R3.5, TASK-012). A Feature that is not blocked
    /// is refused before anything is stopped.
    /// </summary>
    public async Task<OperationResult> UnblockAsync(Guid featureId, string? comment, OperationContext context, CancellationToken cancellationToken = default)
    {
        var result = await coordinator.WithEngineAsync(async (engine, gated) =>
        {
            var status = gated.Features.AsNoTracking().Where(f => f.Id == featureId).Select(f => (FeatureStatus?)f.Status).FirstOrDefault();
            if (status is null)
            {
                return OperationResult.NotFound(Subject);
            }

            var workflow = new FeatureWorkflow(gated, SystemClock.Instance);
            if (status != FeatureStatus.Blocked)
            {
                return new OperationResult(workflow.Unblock(featureId, comment, context.Author));
            }

            Settle(engine, gated, featureId);
            return await OperationRunner.CommitAsync(gated, context, () =>
            {
                var unblocked = workflow.Unblock(featureId, comment, context.Author);
                if (unblocked.Ok)
                {
                    // The operator's Unblock is an operator action: the attempt count starts again (WI-133 R5.5).
                    ResolutionBudget.Reset(gated.Features.Single(f => f.Id == featureId));
                    gated.SaveChanges();
                }

                return new OperationResult(unblocked);
            }, cancellationToken);
        }, cancellationToken);
        return Notify(featureId, result);
    }

    public Task<OperationResult> ReturnAsync(Guid featureId, string? comment, OperationContext context, CancellationToken cancellationToken = default) =>
        Workflow(featureId, context, (w, _) => w.ReturnToImplementation(featureId, comment ?? "", context.Author), cancellationToken);

    /// <summary>
    /// Approval to Complete. The merge check runs before the gate; every call that changes state runs inside it, stops the
    /// Feature's runs (a review may be working in its copy) and clears the run request first (D9, D18).
    /// </summary>
    public async Task<OperationResult> CompleteAsync(Guid featureId, bool confirmed, OperationContext context, CancellationToken cancellationToken = default)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        var feature = await LoadWithRepo(db, featureId, cancellationToken);
        if (feature is null)
        {
            return OperationResult.NotFound(Subject);
        }

        var localOnly = Core.Git.LocalOnlyProbe.IsLocalOnly(feature, localGit);
        var merged = localOnly ? LocallyMerged(feature) : await MergedAsync(feature, confirmed);
        if (!merged && !confirmed)
        {
            return new OperationResult(new FeatureWorkflow(db, SystemClock.Instance).CompleteFromApproval(featureId, merged, confirmed: false, context.Author, localOnly));
        }

        var result = await coordinator.WithEngineAsync(async (engine, gated) =>
        {
            if (gated.Features.AsNoTracking().FirstOrDefault(f => f.Id == featureId)?.Status != FeatureStatus.Approval)
            {
                return new OperationResult(WorkflowResult.Fail("The Feature is no longer in Approval; refresh the board."));
            }

            Settle(engine, gated, featureId);
            return await OperationRunner.CommitAsync(gated, context,
                () => new OperationResult(new FeatureWorkflow(gated, SystemClock.Instance).CompleteFromApproval(featureId, merged, confirmed, context.Author, localOnly)),
                cancellationToken);
        }, cancellationToken);
        return Notify(featureId, result);
    }

    /// <summary>Implementation to Approval or Complete by hand (Req 23-25). An unconfirmed call only answers with what applies.</summary>
    public async Task<OperationResult> MoveAsync(Guid featureId, FeatureStatus? target, bool confirmed, OperationContext context, CancellationToken cancellationToken = default)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        var feature = await LoadWithRepo(db, featureId, cancellationToken);
        if (feature is null)
        {
            return OperationResult.NotFound(Subject);
        }

        var to = target ?? FeatureStatus.Implementation;
        var merged = to == FeatureStatus.Complete && await MergedAsync(feature, confirmed);
        var busy = feature.RunRequested || await db.AgentRuns.AnyAsync(r => r.FeatureId == featureId && r.EndedAt == null, cancellationToken);
        if (!confirmed)
        {
            return new OperationResult(new FeatureWorkflow(db, SystemClock.Instance).ManualMove(featureId, to, merged, busy, confirmed: false, context.Author));
        }

        var result = await coordinator.WithEngineAsync(async (engine, gated) =>
        {
            var workflow = new FeatureWorkflow(gated, SystemClock.Instance);
            // Re-checked inside the gate: a stale request or a bad target fails before any run is stopped.
            var check = workflow.ManualMove(featureId, to, merged, busy, confirmed: false, context.Author);
            if (check.Warning is null)
            {
                return new OperationResult(check);
            }

            Settle(engine, gated, featureId);
            return await OperationRunner.CommitAsync(gated, context,
                () => new OperationResult(workflow.ManualMove(featureId, to, merged, busy, confirmed: true, context.Author)),
                cancellationToken);
        }, cancellationToken);
        return Notify(featureId, result);
    }

    /// <summary>
    /// Resolves a log entry (WI-132 R3.8-R3.10). Without a run the operator resolves it (A8); with one, the run must belong
    /// to the Feature, be open and be allowed to (<see cref="LogResolutionRules"/>). Manager directives never resolve.
    /// </summary>
    public Task<OperationResult> ResolveLogAsync(Guid featureId, Guid logId, string? note, Guid? runId, OperationContext context, CancellationToken cancellationToken = default)
    {
        if (context.Author.Origin == LogAuthor.ManagerOrigin)
        {
            return Task.FromResult(OperationResult.Forbidden(LogResolutionRules.ManagerRefusal));
        }

        if (string.IsNullOrWhiteSpace(note))
        {
            return Task.FromResult(OperationResult.Invalid("A resolution note is required: say what handled the entry."));
        }

        return Resolution(featureId, logId, runId, context, (w, run) =>
            w.Resolve(featureId, logId, run is null ? LogResolution.Operator : LogResolution.Agent, run?.Id, note), cancellationToken);
    }

    /// <summary>Reopens a resolved log entry under the same rules as resolving it (WI-132 R3.8-R3.10).</summary>
    public Task<OperationResult> ReopenLogAsync(Guid featureId, Guid logId, Guid? runId, OperationContext context, CancellationToken cancellationToken = default) =>
        context.Author.Origin == LogAuthor.ManagerOrigin
            ? Task.FromResult(OperationResult.Forbidden(LogResolutionRules.ManagerRefusal))
            : Resolution(featureId, logId, runId, context, (w, run) =>
                w.Reopen(featureId, logId, run is null ? LogResolution.Operator : LogResolution.Agent, run?.Id), cancellationToken);

    private async Task<OperationResult> Resolution(
        Guid featureId, Guid logId, Guid? runId, OperationContext context, Func<FeatureWorkflow, AgentRun?, WorkflowResult> action, CancellationToken cancellationToken)
    {
        var result = await runner.RunAsync(context, db =>
        {
            var log = db.FeatureLogs.Where(l => l.Id == logId && l.FeatureId == featureId)
                .Select(l => new { l.Id, l.Sequence, l.Type, l.Status }).FirstOrDefault();
            if (log is null)
            {
                return OperationResult.NotFound("Log entry");
            }

            AgentRun? run = null;
            if (runId is { } id)
            {
                run = db.AgentRuns.FirstOrDefault(r => r.Id == id);
                if (run is null || run.FeatureId != featureId)
                {
                    return OperationResult.NotFound("Run");
                }

                if (run.EndedAt is not null || run.Reported)
                {
                    return new OperationResult(WorkflowResult.Fail("This run has ended or already reported; it cannot resolve or reopen entries."));
                }

                var latestBlock = db.FeatureLogs.Where(l => l.FeatureId == featureId && l.Type == LogType.Block && l.Status == run.Status)
                    .OrderByDescending(l => l.Sequence).Select(l => (long?)l.Sequence).FirstOrDefault();
                if (LogResolutionRules.Refusal(run, new LogResolutionRules.Entry(log.Sequence, log.Type, log.Status), latestBlock) is { } refusal)
                {
                    return OperationResult.Forbidden(refusal);
                }
            }

            return new OperationResult(action(new FeatureWorkflow(db, SystemClock.Instance), run));
        }, cancellationToken);
        if (result.Result.Ok)
        {
            events.Publish("feature", featureId); // no coordinator trigger: a resolution changes no state the loop acts on
        }

        return result;
    }

    /// <summary>Runs a workflow call after the not-found check, then notifies the board and wakes the loop.</summary>
    private async Task<OperationResult> Workflow(Guid featureId, OperationContext context, Func<FeatureWorkflow, DevCraftDbContext, WorkflowResult> action, CancellationToken cancellationToken)
    {
        var result = await runner.RunAsync(context, db => db.Features.Any(f => f.Id == featureId)
            ? new OperationResult(action(new FeatureWorkflow(db, SystemClock.Instance), db))
            : OperationResult.NotFound(Subject), cancellationToken);
        return Notify(featureId, result);
    }

    private OperationResult Notify(Guid featureId, OperationResult result)
    {
        if (result.Result.Ok)
        {
            events.Publish("feature", featureId);
            coordinator.Trigger();
        }

        return result;
    }

    private static Task<Feature?> LoadWithRepo(DevCraftDbContext db, Guid featureId, CancellationToken cancellationToken) =>
        db.Features.Include(f => f.Repo).ThenInclude(r => r!.RepoGroup).FirstOrDefaultAsync(f => f.Id == featureId, cancellationToken);

    /// <summary>
    /// A local-only Feature is merged when DevCraft or the operator recorded the merge, or its reviewed commit (else the
    /// tip) is on the base (WI-143 TASK-059). A squash merge is not recognised.
    /// </summary>
    private bool LocallyMerged(Feature feature)
    {
        if (feature.LocalMergeStatus is LocalMergeStatus.Merged or LocalMergeStatus.MergedManually)
        {
            return true;
        }

        if (feature.Repo is null || string.IsNullOrWhiteSpace(feature.Branch))
        {
            return false;
        }

        var path = WorkingCopyAllocator.PathOf(feature.Repo);
        var resolved = localGit.ResolveLocalBase(path, options.BaseBranch);
        var commit = feature.ReviewedCommit ?? localGit.Tip(path, feature.Branch);
        return resolved.Branch is not null && commit is not null && localGit.IsAncestor(path, commit, resolved.Branch);
    }

    /// <summary>Asks <c>gh</c> whether the pull request is merged; slow, so it never runs under the engine lock.</summary>
    private async Task<bool> MergedAsync(Feature feature, bool confirmed)
    {
        if (string.IsNullOrWhiteSpace(feature.PullRequestUrl) || confirmed)
        {
            return false;
        }

        var directory = feature.Repo is null ? Path.GetTempPath() : WorkingCopyAllocator.PathOf(feature.Repo);
        return await pullRequests.IsMergedAsync(Directory.Exists(directory) ? directory : Path.GetTempPath(), feature.PullRequestUrl!);
    }

    /// <summary>Stops every open run of the Feature through the engine and clears its run request, before a status change.</summary>
    private static void Settle(AutomationEngine engine, DevCraftDbContext db, Guid featureId)
    {
        engine.StopRuns(featureId, null);
        db.Features.Single(f => f.Id == featureId).RunRequested = false;
        db.SaveChanges();
    }
}
