using DevCraft.Core.Domain.ManagerSync;
using DevCraft.Core.ManagerSync.Api;

namespace DevCraft.Core.ManagerSync;

/// <summary>
/// Runs one sync session (TASK-101, R22 to R24, Research T5). Every session gets a new <c>client_request_id</c> and is
/// checked on return, because Manager hands back an existing session as it is. Batch numbers rise and are never reused.
/// Only a batch whose body says <c>Processed</c> acknowledges its records, at the revision sent. A 422 that names a record
/// of the batch holds that record by kind and resends the rest (WI-151 TASK-051, TASK-052); any other 422, or a 413, is bisected
/// under new numbers until the refused record is alone, and that record is held with Manager's reason; the same is done
/// for a type that got a 5xx on <see cref="ManagerBatchFailureTracker.Threshold"/> consecutive healthy cycles (A11), except
/// that a 5xx on both halves of a split stops the session with nothing held, because it is not one record's fault. A probe
/// (a record held for a 5xx whose retry window ended, sent alone after the rest of its type) that gets a 5xx on a healthy
/// cycle is held again at once and the session goes on: its siblings already passed (PR #8 review 3, item 1). Any other
/// failure stops the session. It completes as <c>Completed</c> only when every batch was processed and nothing was left out
/// of the plan; a Completed Full or Reconciliation session declares <c>coverage_complete</c> only when the plan's coverage
/// check proves it (WI-151 TASK-091, TASK-093). Nothing is resumed:
/// an interrupted session is simply replaced by the next one, which sends whatever is still unacknowledged.
/// </summary>
public sealed class ManagerSessionRunner(IManagerSyncApi api, ManagerBatchBuilder builder, ManagerSyncRecordStore store, ManagerBatchFailureTracker tracker)
{
    /// <summary>How many times a session create is tried with a fresh id when Manager returns an unusable session.</summary>
    private const int OpenAttempts = 3;

    public async Task<ManagerSessionOutcome> RunAsync(ManagerSessionPlan plan, CancellationToken cancellationToken = default)
    {
        var failed = new List<ManagerSyncEntityType>();
        if (plan.SyncType == ManagerSyncType.Incremental && plan.Records.Count == 0)
        {
            // Nothing changed: no session at all (R21). Full and Reconciliation always send every type.
            return new ManagerSessionOutcome(null, null, 0, 0, null, [], failed);
        }

        var open = await OpenAsync(plan, cancellationToken);
        if (open.Error is not null)
        {
            return new ManagerSessionOutcome(null, null, 0, 0, open.Error, [], failed);
        }

        var run = new Run(plan, open.Session!.Id, failed);
        foreach (var built in builder.Build(plan.Records, plan.SyncType))
        {
            if (WithoutChildrenOfHeld(run, built) is not { } batch)
            {
                continue;
            }

            if (await SendAsync(run, batch, isolatingServerErrors: false, cancellationToken) is { } stop)
            {
                run.Error = stop;
                break;
            }
        }

        var status = run.AllProcessed && !plan.ForcePartial ? ManagerSyncSessionStatus.Completed
            : run.AllProcessed || run.Processed > 0 || run.Held > 0 ? ManagerSyncSessionStatus.Partial
            : ManagerSyncSessionStatus.Failed;
        var message = run.Error?.Message ?? (status == ManagerSyncSessionStatus.Completed ? null : "Some records were not processed.");
        var coverage = status == ManagerSyncSessionStatus.Completed && plan.SyncType != ManagerSyncType.Incremental && plan.Coverage is { } check
            ? await check(run.ProcessedRefs, cancellationToken) == true ? true : (bool?)null
            : null;
        var completion = await api.CompleteSessionAsync(plan.Context, run.SessionId, new ManagerSyncSessionCompletion(status, message, coverage), cancellationToken);
        return new ManagerSessionOutcome(run.SessionId, status, run.Processed, run.Held, run.Error ?? completion.Error, run.Conflicts, failed);
    }

    private async Task<(ManagerSyncSession? Session, ManagerSyncError? Error)> OpenAsync(ManagerSessionPlan plan, CancellationToken cancellationToken)
    {
        for (var attempt = 0; attempt < OpenAttempts; attempt++)
        {
            var result = await api.CreateSessionAsync(plan.Context, new ManagerSyncSessionRequest(Guid.NewGuid(), plan.SyncType, plan.Epoch), cancellationToken);
            if (!result.Succeeded)
            {
                return (null, result.Error);
            }

            var session = result.Value!;
            if (session.Status is ManagerSyncSessionStatus.Started or ManagerSyncSessionStatus.Processing
                && session.SyncType == plan.SyncType
                && session.SourceEpoch == plan.Epoch)
            {
                return (session, null);
            }
        }

        return (null, new ManagerSyncError(ManagerSyncErrorKind.Conflict, 200, "Manager did not open a new sync session."));
    }

    /// <summary>
    /// The batch without records whose parent this session held or skipped: they would be refused for a missing parent and
    /// held for good, while left unsent the next scan holds them as waiting for the parent and releases them with it (R22,
    /// R25a). Returns null when nothing is left to send.
    /// </summary>
    private static ManagerBuiltBatch? WithoutChildrenOfHeld(Run run, ManagerBuiltBatch batch)
    {
        if (run.Blocked.Count == 0)
        {
            return batch;
        }

        var kept = new List<ManagerOutgoingRecord>(batch.Records.Count);
        foreach (var record in batch.Records)
        {
            if (record.Parents?.Any(run.Blocked.Contains) == true)
            {
                run.Blocked.Add(record.Ref);
            }
            else
            {
                kept.Add(record);
            }
        }

        if (kept.Count == batch.Records.Count)
        {
            return batch;
        }

        run.AllProcessed = false;
        return kept.Count == 0 ? null : ManagerBatchBuilder.Create(batch.EntityType, kept);
    }

    /// <summary>Sends one batch; returns the error that stops the session, or null when the batch is done (processed or isolated).</summary>
    private async Task<ManagerSyncError?> SendAsync(Run run, ManagerBuiltBatch batch, bool isolatingServerErrors, CancellationToken cancellationToken) =>
        await PutAsync(run, batch, cancellationToken) is { } error
            ? await HandleFailureAsync(run, batch, error, isolatingServerErrors, cancellationToken)
            : null;

    /// <summary>Puts one batch and acknowledges it when processed; returns the failure, or null when processed.</summary>
    private async Task<ManagerSyncError?> PutAsync(Run run, ManagerBuiltBatch batch, CancellationToken cancellationToken)
    {
        var result = await api.PutBatchAsync(run.Plan.Context, run.SessionId, run.NextBatchNumber++, batch.Batch, cancellationToken);
        if (result.Succeeded && result.Value!.IsProcessed)
        {
            run.Processed += await store.MarkAcknowledgedAsync([.. batch.Records.Select(r => (r.Ref, r.Revision))], cancellationToken);
            run.ProcessedRefs.UnionWith(batch.Records.Select(r => r.Ref));
            return null;
        }

        run.AllProcessed = false;
        return result.Succeeded
            ? new ManagerSyncError(ManagerSyncErrorKind.Unexpected, result.HttpStatus,
                $"Manager did not process the {batch.Batch.EntityType} batch (status {result.Value!.Status}).")
            : result.Error!;
    }

    private async Task<ManagerSyncError?> HandleFailureAsync(Run run, ManagerBuiltBatch batch, ManagerSyncError error, bool isolatingServerErrors, CancellationToken cancellationToken)
    {
        switch (error.Kind)
        {
            case ManagerSyncErrorKind.Validation when Named(batch, error) is { } named:
                return await HoldNamedAsync(run, batch, named, error, isolatingServerErrors, cancellationToken);
            case ManagerSyncErrorKind.Validation:
                return await IsolateAsync(run, batch, error,
                    record => new ManagerHold(ManagerHoldKind.Rejected, ManagerSyncHoldReasons.Rejected(record, error.Message), RetriesOnParentAck: true),
                    isolatingServerErrors, cancellationToken);
            case ManagerSyncErrorKind.PayloadTooLarge:
                return await IsolateAsync(run, batch, error,
                    record => new ManagerHold(ManagerHoldKind.TooLarge, ManagerSyncHoldReasons.TooLarge(record)), isolatingServerErrors, cancellationToken);
            case ManagerSyncErrorKind.ServerFailure when isolatingServerErrors:
                return await IsolateServerFailureAsync(run, batch, error, cancellationToken);
            case ManagerSyncErrorKind.ServerFailure when run.Plan.HeartbeatHealthy && batch.Records is [{ Probe: true } probe]:
                await HoldAsync(run, probe, ServerErrorHold, cancellationToken);
                return null;
            case ManagerSyncErrorKind.ServerFailure when run.Plan.HeartbeatHealthy:
                // A session stops at its first failing batch, so each type counts at most once per session.
                run.FailedTypes.Add(batch.EntityType);
                if (tracker.RecordFailure(batch.EntityType) < ManagerBatchFailureTracker.Threshold)
                {
                    return error;
                }

                tracker.Clear(batch.EntityType);
                return await IsolateServerFailureAsync(run, batch, error, cancellationToken);
            case ManagerSyncErrorKind.EpochConflict:
                run.Conflicts.Add(batch.EntityType);
                return error;
            default:
                return error;
        }
    }

    /// <summary>
    /// Holds a lone refused record, or bisects the batch and sends each half under new numbers. An empty batch (Full and
    /// Reconciliation send one for a type with no records, R25) has nothing to hold or split, so its error stops the session.
    /// </summary>
    private async Task<ManagerSyncError?> IsolateAsync(
        Run run,
        ManagerBuiltBatch batch,
        ManagerSyncError error,
        Func<ManagerOutgoingRecord, ManagerHold> reason,
        bool isolatingServerErrors,
        CancellationToken cancellationToken)
    {
        if (batch.Records.Count == 0)
        {
            return error;
        }

        if (batch.Records.Count == 1)
        {
            await HoldAsync(run, batch.Records[0], reason(batch.Records[0]), cancellationToken);
            return null;
        }

        foreach (var half in builder.Split(batch))
        {
            if (await SendAsync(run, half, isolatingServerErrors, cancellationToken) is { } stop)
            {
                return stop;
            }
        }

        return null;
    }

    /// <summary>
    /// Bisects a batch that keeps getting a 5xx (A11). A poison record shows as one half failing and the other passing, so
    /// only then is the failing half followed down to the record, which is held. When both halves fail, or the batch is a
    /// single record with no passing sibling to compare with, the failure is not limited to one record (for example the
    /// batch endpoint is down while the heartbeat still answers): the session stops as a server failure and nothing is held.
    /// </summary>
    private async Task<ManagerSyncError?> IsolateServerFailureAsync(Run run, ManagerBuiltBatch batch, ManagerSyncError error, CancellationToken cancellationToken)
    {
        if (batch.Records.Count < 2)
        {
            return error;
        }

        var failures = new List<(ManagerBuiltBatch Half, ManagerSyncError Error)>(2);
        foreach (var half in builder.Split(batch))
        {
            if (await PutAsync(run, half, cancellationToken) is { } failure)
            {
                failures.Add((half, failure));
            }
        }

        if (failures.Count == 2 && failures.All(f => f.Error.Kind == ManagerSyncErrorKind.ServerFailure))
        {
            return failures[0].Error;
        }

        foreach (var (half, failure) in failures)
        {
            var stop = failure.Kind == ManagerSyncErrorKind.ServerFailure
                ? await ServerFailingHalfAsync(run, half, failure, cancellationToken)
                : await HandleFailureAsync(run, half, failure, true, cancellationToken);
            if (stop is not null)
            {
                return stop;
            }
        }

        return null;
    }

    /// <summary>A half that got a 5xx while its sibling passed: a lone record is the poison record; a larger half is bisected again.</summary>
    private async Task<ManagerSyncError?> ServerFailingHalfAsync(Run run, ManagerBuiltBatch half, ManagerSyncError error, CancellationToken cancellationToken)
    {
        if (half.Records.Count == 1)
        {
            await HoldAsync(run, half.Records[0], ServerErrorHold, cancellationToken);
            return null;
        }

        return await IsolateServerFailureAsync(run, half, error, cancellationToken);
    }

    /// <summary>
    /// The record a reason-coded 422 names, when it is in this batch (TASK-051). A rejection for another type or a source ID
    /// not in the batch is treated as having no reason code, so the batch is bisected as before.
    /// </summary>
    private static ManagerOutgoingRecord? Named(ManagerBuiltBatch batch, ManagerSyncError error) =>
        error.Rejection is { } rejection && rejection.EntityType == ManagerSyncEntityTypes.WireName(batch.EntityType)
            ? batch.Records.FirstOrDefault(r => r.Ref.SourceId == rejection.SourceId)
            : null;

    /// <summary>Holds the record Manager named and sends the rest of the batch again under a new number (TASK-051, R13).</summary>
    private async Task<ManagerSyncError?> HoldNamedAsync(
        Run run, ManagerBuiltBatch batch, ManagerOutgoingRecord named, ManagerSyncError error, bool isolatingServerErrors, CancellationToken cancellationToken)
    {
        await HoldAsync(run, named, HoldFor(named, error.Rejection!, error.Message), cancellationToken);
        var rest = batch.Records.Where(r => r.Ref != named.Ref).ToList();
        return rest.Count == 0 ? null : await SendAsync(run, ManagerBatchBuilder.Create(batch.EntityType, rest), isolatingServerErrors, cancellationToken);
    }

    /// <summary>A missing parent is a dependency hold on that parent; anything else reason-coded is a data rejection (TASK-052).</summary>
    private static ManagerHold HoldFor(ManagerOutgoingRecord record, ManagerRecordRejection rejection, string message)
    {
        var reason = ManagerSyncHoldReasons.Rejected(record, message);
        if (rejection.Reason != ManagerRejectionReason.MissingParent)
        {
            return new ManagerHold(ManagerHoldKind.Rejected, reason);
        }

        var parentType = ManagerSyncEntityTypes.DependencyOrder.Cast<ManagerSyncEntityType?>()
            .FirstOrDefault(t => ManagerSyncEntityTypes.WireName(t!.Value) == rejection.ParentEntityType);
        ManagerSyncRef? parent = parentType is { } type && rejection.ParentSourceId is { } id ? new ManagerSyncRef(type, id) : null;
        return new ManagerHold(ManagerHoldKind.Dependency, reason, parent, RetriesOnParentAck: true);
    }

    private static readonly ManagerHold ServerErrorHold = new(ManagerHoldKind.ServerError, ManagerSyncHoldReasons.ServerError);

    private async Task HoldAsync(Run run, ManagerOutgoingRecord record, ManagerHold reason, CancellationToken cancellationToken)
    {
        run.Blocked.Add(record.Ref);
        if (await store.SetHeldAsync(record.Ref.EntityType, record.Ref.SourceId, reason, cancellationToken))
        {
            run.Held++;
        }
    }

    private sealed class Run(ManagerSessionPlan plan, Guid sessionId, List<ManagerSyncEntityType> failedTypes)
    {
        public ManagerSessionPlan Plan { get; } = plan;

        public Guid SessionId { get; } = sessionId;

        /// <summary>Types that got a 5xx on a healthy cycle in this session (at most one, as the session then stops).</summary>
        public List<ManagerSyncEntityType> FailedTypes { get; } = failedTypes;

        public List<ManagerSyncEntityType> Conflicts { get; } = [];

        /// <summary>Records held in this session, and their children that were therefore not sent.</summary>
        public HashSet<ManagerSyncRef> Blocked { get; } = [];

        public int NextBatchNumber { get; set; } = 1;

        public bool AllProcessed { get; set; } = true;

        public int Processed { get; set; }

        /// <summary>Records Manager processed in this session, for the coverage check.</summary>
        public HashSet<ManagerSyncRef> ProcessedRefs { get; } = [];

        public int Held { get; set; }

        public ManagerSyncError? Error { get; set; }
    }
}
