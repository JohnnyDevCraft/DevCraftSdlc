using DevCraft.Core.Domain.ManagerSync;
using DevCraft.Core.ManagerSync.Api;

namespace DevCraft.Core.ManagerSync;

/// <summary>
/// Runs one sync session (TASK-101, R22 to R24, Research T5). Every session gets a new <c>client_request_id</c> and is
/// checked on return, because Manager hands back an existing session as it is. Batch numbers rise and are never reused.
/// Only a batch whose body says <c>Processed</c> acknowledges its records, at the revision sent. A 422 or 413 is bisected
/// under new numbers until the refused record is alone, and that record is held with Manager's reason; the same is done
/// for a type that got a 5xx on <see cref="ManagerBatchFailureTracker.Threshold"/> consecutive healthy cycles (A11). Any other
/// failure stops the session. It completes as <c>Completed</c> only when every batch was processed. Nothing is resumed:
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
        var completion = await api.CompleteSessionAsync(plan.Context, run.SessionId, new ManagerSyncSessionCompletion(status, message), cancellationToken);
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
    private async Task<ManagerSyncError?> SendAsync(Run run, ManagerBuiltBatch batch, bool isolatingServerErrors, CancellationToken cancellationToken)
    {
        var plan = run.Plan;
        var result = await api.PutBatchAsync(plan.Context, run.SessionId, run.NextBatchNumber++, batch.Batch, cancellationToken);
        if (result.Succeeded && result.Value!.IsProcessed)
        {
            run.Processed += await store.MarkAcknowledgedAsync([.. batch.Records.Select(r => (r.Ref, r.Revision))], cancellationToken);
            return null;
        }

        run.AllProcessed = false;
        if (result.Succeeded)
        {
            return new ManagerSyncError(ManagerSyncErrorKind.Unexpected, result.HttpStatus,
                $"Manager did not process the {batch.Batch.EntityType} batch (status {result.Value!.Status}).");
        }

        var error = result.Error!;
        switch (error.Kind)
        {
            case ManagerSyncErrorKind.Validation:
                return await IsolateAsync(run, batch, error, record => ManagerSyncHoldReasons.Rejected(record, error.Message), isolatingServerErrors, cancellationToken);
            case ManagerSyncErrorKind.PayloadTooLarge:
                return await IsolateAsync(run, batch, error, ManagerSyncHoldReasons.TooLarge, isolatingServerErrors, cancellationToken);
            case ManagerSyncErrorKind.ServerFailure when isolatingServerErrors:
                return await IsolateAsync(run, batch, error, _ => ManagerSyncHoldReasons.ServerError, true, cancellationToken);
            case ManagerSyncErrorKind.ServerFailure when plan.HeartbeatHealthy:
                if (run.FailedTypes.Contains(batch.EntityType))
                {
                    return error;
                }

                run.FailedTypes.Add(batch.EntityType);
                if (tracker.RecordFailure(batch.EntityType) < ManagerBatchFailureTracker.Threshold)
                {
                    return error;
                }

                tracker.Clear(batch.EntityType);
                return await IsolateAsync(run, batch, error, _ => ManagerSyncHoldReasons.ServerError, true, cancellationToken);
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
        Func<ManagerOutgoingRecord, string> reason,
        bool isolatingServerErrors,
        CancellationToken cancellationToken)
    {
        if (batch.Records.Count == 0)
        {
            return error;
        }

        if (batch.Records.Count == 1)
        {
            var record = batch.Records[0];
            run.Blocked.Add(record.Ref);
            if (await store.SetHeldAsync(record.Ref.EntityType, record.Ref.SourceId, reason(record), cancellationToken))
            {
                run.Held++;
            }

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

    private sealed class Run(ManagerSessionPlan plan, Guid sessionId, List<ManagerSyncEntityType> failedTypes)
    {
        public ManagerSessionPlan Plan { get; } = plan;

        public Guid SessionId { get; } = sessionId;

        /// <summary>Types that got a 5xx on a healthy cycle in this session; each counts once toward isolation.</summary>
        public List<ManagerSyncEntityType> FailedTypes { get; } = failedTypes;

        public List<ManagerSyncEntityType> Conflicts { get; } = [];

        /// <summary>Records held in this session, and their children that were therefore not sent.</summary>
        public HashSet<ManagerSyncRef> Blocked { get; } = [];

        public int NextBatchNumber { get; set; } = 1;

        public bool AllProcessed { get; set; } = true;

        public int Processed { get; set; }

        public int Held { get; set; }

        public ManagerSyncError? Error { get; set; }
    }
}
