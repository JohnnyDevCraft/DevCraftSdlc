using DevCraft.Core;
using DevCraft.Core.Domain.ManagerSync;
using DevCraft.Core.Logging;
using DevCraft.Core.ManagerSync;
using DevCraft.Core.ManagerSync.Api;
using DevCraft.Core.ManagerSync.Connection;
using DevCraft.Core.ManagerSync.Directives;
using DevCraft.Core.Workflow;
using DevCraft.Service.Operations;
using Microsoft.Extensions.Logging;

namespace DevCraft.Service.ManagerSync.Directives;

/// <summary>
/// Runs Manager's directives exactly once each (TASK-121, TASK-123; R26 to R33a). Nothing is acknowledged or run unless
/// both opt-ins are on (the waiting count comes from the heartbeat). Each directive goes through the journal: Received, then
/// acknowledged and continued only when Manager answers <c>Acknowledged</c>; Started with an InProgress event; the R28
/// pre-checks; the shared operation with the Manager author, engine serialization and the journal's Applied write in the
/// same transaction; then one final event, after which the entry is Reported. Entries of the current origin left
/// unfinished by a crash or a lost response resume from their state (A7); Applied entries only resend their stored final
/// event, so no non-final status ever follows a final one (R32). The executor never takes the engine lock itself; only
/// the operations do (A6).
/// </summary>
public sealed class ManagerDirectiveExecutor(
    IManagerSyncApi api,
    IManagerDirectiveJournal journal,
    ManagerDirectivePreCheck preCheck,
    ManagerDirectiveRules rules,
    ManagerSyncSettingsStore settingsStore,
    IServiceActivityLog log,
    IClock clock) : IManagerDirectiveProcessor
{
    private const string Category = "Manager";

    public async Task ProcessAsync(ManagerDirectiveCycleContext context, CancellationToken cancellationToken)
    {
        var call = await context.CallContext(cancellationToken);
        var pending = await api.GetPendingDirectivesAsync(call, cancellationToken);
        if (!pending.Succeeded)
        {
            log.Log(LogLevel.Warning, Category, "directives-pull-failed", $"Could not read pending directives from DevCraft Manager: {pending.Error!.Message}");
            return;
        }

        var delivered = pending.Value!.GroupBy(d => d.Id).Select(g => g.First()).ToList();
        var settings = await settingsStore.GetAsync(cancellationToken);
        if (!settings.DirectivesEnabled || !context.ServerDirectivesEnabled)
        {
            // R26, R7: nothing is acknowledged or run. The waiting count the operator sees has one owner, the cycle's
            // heartbeat record (ManagerSyncCycle), so it is not written here.
            return;
        }

        var serverClock = new ManagerServerClock(context.ServerClockOffset);
        var seen = new HashSet<Guid>();
        foreach (var directive in delivered)
        {
            seen.Add(directive.Id);
            if (await ReceiveAsync(context, directive, cancellationToken) is { } entry)
            {
                await HandleAsync(context, entry, directive, delivered: true, serverClock, cancellationToken);
            }
        }

        // Manager does not deliver InProgress directives again (R31): resume what the journal left unfinished.
        foreach (var entry in await journal.UnfinishedAsync(context.Origin, cancellationToken))
        {
            if (!seen.Contains(Guid.Parse(entry.DirectiveId)) && journal.ReadDirective(entry) is { } directive)
            {
                await HandleAsync(context, entry, directive, delivered: false, serverClock, cancellationToken);
            }
        }
    }

    public async Task FlushEventsAsync(ManagerDirectiveCycleContext context, CancellationToken cancellationToken)
    {
        var serverClock = new ManagerServerClock(context.ServerClockOffset);
        foreach (var entry in await journal.UnfinishedAsync(context.Origin, cancellationToken))
        {
            if (entry.State == ManagerDirectiveState.Applied)
            {
                await ReportAsync(context, entry, serverClock, cancellationToken);
            }
        }
    }

    /// <summary>
    /// Journals one delivered directive, or null when it cannot be (a malformed directive, for example): the failure is
    /// logged and never stops the other directives or the resume pass (review N1).
    /// </summary>
    private async Task<ManagerDirectiveJournalEntry?> ReceiveAsync(ManagerDirectiveCycleContext context, ManagerSyncDirective directive, CancellationToken cancellationToken)
    {
        try
        {
            return await journal.ReceiveAsync(context.Origin, directive, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            log.Log(LogLevel.Error, Category, "directive-failed",
                $"Directive {directive.Type} {directive.Id} could not be recorded ({exception.GetType().Name}); it is retried next cycle.", exception);
            return null;
        }
    }

    /// <summary>
    /// Moves one entry on from its journal state (A7); a failure here is logged and never stops the other directives.
    /// Received re-acknowledges. An Acknowledged entry Manager no longer delivers (it delivers Acknowledged ones every poll)
    /// is acknowledged again to learn whether it was canceled or expired meanwhile. Acknowledged and Started re-check and
    /// run. Applied only resends its final event. Reported and Abandoned never run again (R30, A8).
    /// </summary>
    private async Task HandleAsync(
        ManagerDirectiveCycleContext context,
        ManagerDirectiveJournalEntry entry,
        ManagerSyncDirective directive,
        bool delivered,
        ManagerServerClock serverClock,
        CancellationToken cancellationToken)
    {
        try
        {
            var acknowledge = entry.State == ManagerDirectiveState.Received || (entry.State == ManagerDirectiveState.Acknowledged && !delivered);
            if (acknowledge && !await AcknowledgeAsync(context, entry, serverClock, cancellationToken))
            {
                return;
            }

            if (acknowledge || entry.State is ManagerDirectiveState.Acknowledged or ManagerDirectiveState.Started)
            {
                await RunAsync(context, entry, directive, serverClock, cancellationToken);
            }
            else if (entry.State == ManagerDirectiveState.Applied)
            {
                await ReportAsync(context, entry, serverClock, cancellationToken);
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            log.Log(LogLevel.Error, Category, "directive-failed",
                $"Directive {entry.Type} {entry.DirectiveId} could not be handled ({exception.GetType().Name}); it is retried next cycle.", exception);
        }
    }

    /// <summary>
    /// Acknowledges; true only when Manager answers Acknowledged (R26). Any other answer ends the entry, InProgress too:
    /// it means this journal lost its state (a restored database, say), and running again would break exactly-once.
    /// Manager never delivers an InProgress directive again (R31), so that one is closed as Failed and the final event is
    /// sent (and resent until delivered), or it would stay InProgress on Manager for good (review 2, N1).
    /// </summary>
    private async Task<bool> AcknowledgeAsync(
        ManagerDirectiveCycleContext context, ManagerDirectiveJournalEntry entry, ManagerServerClock serverClock, CancellationToken cancellationToken)
    {
        var directiveId = Guid.Parse(entry.DirectiveId);
        var answer = await api.AcknowledgeDirectiveAsync(await context.CallContext(cancellationToken), directiveId, cancellationToken);
        if (!answer.Succeeded)
        {
            // Still Received: acknowledged again next cycle (acknowledge is idempotent on Manager).
            log.Log(LogLevel.Warning, Category, "directive-ack-failed", $"Could not acknowledge directive {entry.Type} {entry.DirectiveId}: {answer.Error!.Message}");
            return false;
        }

        var status = answer.Value!.Status;
        if (status != ManagerSyncDirectiveStatus.Acknowledged)
        {
            var message = ManagerDirectiveMessages.NotRun(status.ToString());
            log.Log(LogLevel.Information, Category, "directive-not-run", $"Directive {entry.Type} {entry.DirectiveId}: {message}");
            if (status != ManagerSyncDirectiveStatus.InProgress)
            {
                await journal.EndAsync(entry.Id, message, cancellationToken);
                return false;
            }

            await journal.CloseAsync(entry.Id, ManagerDirectiveOutcome.Failed, message, cancellationToken);
            if (await journal.FindAsync(entry.Origin, Guid.Parse(entry.DirectiveId), cancellationToken) is { State: ManagerDirectiveState.Applied } closed)
            {
                await ReportAsync(context, closed, serverClock, cancellationToken);
            }

            return false;
        }

        await journal.MoveToAsync(entry.Id, ManagerDirectiveState.Acknowledged, cancellationToken);
        return true;
    }

    /// <summary>Started, InProgress, the pre-checks and the operation, then the final event (R28 to R32).</summary>
    private async Task RunAsync(
        ManagerDirectiveCycleContext context, ManagerDirectiveJournalEntry entry, ManagerSyncDirective directive, ManagerServerClock serverClock, CancellationToken cancellationToken)
    {
        await journal.MoveToAsync(entry.Id, ManagerDirectiveState.Started, cancellationToken);
        var startedAt = clock.UtcNow;
        var inProgress = new ManagerSyncDirectiveEvent(entry.InProgressEventId, ManagerSyncDirectiveStatus.InProgress, ServerTime(startedAt, serverClock));
        if (!await SendAsync(context, entry, inProgress, cancellationToken))
        {
            // Stays Started: InProgress (same id) is sent again before it runs, so it can never follow the final event.
            return;
        }

        var verdict = await DecideAsync(entry, directive, serverClock, cancellationToken);
        if (verdict is not null)
        {
            await journal.CloseAsync(entry.Id, verdict.Outcome, verdict.Message, cancellationToken);
        }

        var applied = await journal.FindAsync(entry.Origin, Guid.Parse(entry.DirectiveId), cancellationToken);
        log.Log(applied?.Outcome == ManagerDirectiveOutcome.Failed ? LogLevel.Error : LogLevel.Information, Category, "directive-applied",
            $"Directive {entry.Type} {entry.DirectiveId} from DevCraft Manager: {applied?.Outcome} ({applied?.Message}).");
        if (applied is { State: ManagerDirectiveState.Applied })
        {
            await ReportAsync(context, applied, serverClock, cancellationToken);
        }
    }

    /// <summary>
    /// The verdict to close the entry with, or null when the operation succeeded and its Applied write already committed
    /// with the effect (R30).
    /// </summary>
    private async Task<ManagerDirectiveVerdict?> DecideAsync(
        ManagerDirectiveJournalEntry entry, ManagerSyncDirective directive, ManagerServerClock serverClock, CancellationToken cancellationToken)
    {
        if (await preCheck.RejectionAsync(directive, serverClock, cancellationToken) is { } reason)
        {
            return ManagerDirectiveVerdict.Rejected(reason);
        }

        var success = ManagerDirectiveMessages.Applied(directive.Type);
        var operation = new OperationContext(LogAuthor.Manager)
        {
            SerializeWithEngine = true,
            BeforeCommit = (db, ct) => journal.ApplyAsync(db, entry.Id, ManagerDirectiveOutcome.Completed, success, ct),
        };

        ManagerDirectiveVerdict verdict;
        try
        {
            // Every change a directive makes is the Manager's, including its direct contexts (WI-140 R5.2, Analysis A6).
            using (Core.Announce.ChangeScope.Enter(new Core.Announce.ChangeScope(Core.Announce.AnnounceOrigin.Manager)))
            {
                verdict = await rules.ApplyAsync(directive, ManagerDirectiveTarget.Of(directive)!, serverClock, operation, cancellationToken);
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            log.Log(LogLevel.Error, Category, "directive-error", $"Directive {entry.Type} {entry.DirectiveId} failed ({exception.GetType().Name}).", exception);
            return ManagerDirectiveVerdict.Failed(ManagerDirectiveMessages.Failed(directive.Type));
        }

        return verdict.Outcome == ManagerDirectiveOutcome.Completed ? null : verdict;
    }

    /// <summary>Sends the stored final event (same id every time) and marks the entry Reported once delivered.</summary>
    private async Task ReportAsync(ManagerDirectiveCycleContext context, ManagerDirectiveJournalEntry entry, ManagerServerClock serverClock, CancellationToken cancellationToken)
    {
        var status = entry.Outcome switch
        {
            ManagerDirectiveOutcome.Completed => ManagerSyncDirectiveStatus.Completed,
            ManagerDirectiveOutcome.Rejected => ManagerSyncDirectiveStatus.Rejected,
            _ => ManagerSyncDirectiveStatus.Failed,
        };
        var final = new ManagerSyncDirectiveEvent(entry.FinalEventId, status, ServerTime(entry.AppliedAt ?? clock.UtcNow, serverClock), entry.Message);
        if (await SendAsync(context, entry, final, cancellationToken))
        {
            await journal.MoveToAsync(entry.Id, ManagerDirectiveState.Reported, cancellationToken);
        }
    }

    private async Task<bool> SendAsync(ManagerDirectiveCycleContext context, ManagerDirectiveJournalEntry entry, ManagerSyncDirectiveEvent directiveEvent, CancellationToken cancellationToken)
    {
        var sent = await api.SendDirectiveEventAsync(await context.CallContext(cancellationToken), Guid.Parse(entry.DirectiveId), directiveEvent, cancellationToken);
        if (!sent.Succeeded)
        {
            log.Log(LogLevel.Warning, Category, "directive-event-failed",
                $"Could not report {directiveEvent.NewStatus} for directive {entry.Type} {entry.DirectiveId}; retried later: {sent.Error!.Message}");
        }

        return sent.Succeeded;
    }

    /// <summary>A local UTC time in Manager's clock (A9), as Manager expects for <c>occurred_at</c>.</summary>
    private static DateTimeOffset ServerTime(DateTime localUtc, ManagerServerClock serverClock) =>
        new(DateTime.SpecifyKind(localUtc, DateTimeKind.Utc) + serverClock.Offset, TimeSpan.Zero);
}
