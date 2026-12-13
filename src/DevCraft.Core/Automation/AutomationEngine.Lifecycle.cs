using DevCraft.Core.Domain;
using DevCraft.Core.Logging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace DevCraft.Core.Automation;

/// <summary>
/// The run lifecycle (Spec R4, R6): one stop sequence for every ending. A stop request is saved with its reason before
/// any signal; a graceful stop is forced after the grace period; the window is closed only once the session is over;
/// the run is closed last, so the Feature stays active (and holds its working copy) until its old agent is gone. Only
/// an accepted report completes a run (R4.1).
/// </summary>
public sealed partial class AutomationEngine
{
    private static readonly TimeSpan InlinePoll = TimeSpan.FromMilliseconds(250);

    /// <summary>
    /// How long a wait marker must stand, with no operator input, before it is a confirmed wait (WI-133 PD8, Analysis A1).
    /// A constant, not a setting: it gives an operator who reads or replies time before the session is ended (R1.6).
    /// </summary>
    public static readonly TimeSpan InputWaitGrace = TimeSpan.FromMinutes(5);

    /// <summary>Stops every open run of a Feature or Work Item (CL-032, Spec R6.2) and closes them Canceled.</summary>
    public void StopRuns(Guid? featureId, Guid? workItemId)
    {
        var featureIds = featureId is null
            ? db.Features.Where(f => f.WorkItemId == workItemId).Select(f => f.Id).ToList()
            : [featureId.Value];
        var runs = db.AgentRuns.Where(r => r.EndedAt == null
                                           && ((r.FeatureId != null && featureIds.Contains(r.FeatureId.Value))
                                               || (workItemId != null && r.WorkItemId == workItemId)))
            .ToList();
        var sessions = new List<(AgentRun Run, SessionIdentity Identity)>();
        foreach (var run in runs)
        {
            if (RunSessions.IdentityOf(run) is { } identity)
            {
                MarkStop(run, AgentRunEndReason.Cancel);
                sessions.Add((run, identity));
            }
            else
            {
                // A run with no identity (a beta.12 window) owns nothing and is never signalled.
                run.EndReason = AgentRunEndReason.Cancel;
                Close(run, AgentRunOutcome.Canceled);
                NoteOnFeature(run, RunMessages.Canceled, block: false);
            }
        }

        db.SaveChanges();
        StopInline(sessions);
        db.SaveChanges();
    }

    /// <summary>
    /// Stops every owned session because the service is stopping (Spec R6.1): new launches are refused from now on, each
    /// open run's session is stopped and its window closed, an unreported run closes Released (no block, no failure) and a
    /// run that reported, even during the wait, closes with its reported outcome. Failed windows still at their review
    /// prompt are closed too (TASK-069). Runs with no identity are never signalled. <paramref name="grace"/> replaces the
    /// configured stop grace when the service's stop deadline leaves less (code review #1).
    /// </summary>
    public void StopForShutdown(TimeSpan? grace = null)
    {
        options.Stopping = true;
        var sessions = new List<(AgentRun Run, SessionIdentity Identity)>();
        foreach (var run in db.AgentRuns.Where(r => r.EndedAt == null).ToList())
        {
            if (RunSessions.IdentityOf(run) is not { } identity)
            {
                continue;
            }

            if (run.StopRequestedAt is null)
            {
                MarkStop(run, AgentRunEndReason.ServiceStop);
            }

            sessions.Add((run, identity));
        }

        db.SaveChanges();
        StopInline(sessions, grace);
        CloseLingeringWindows();
        db.SaveChanges();
    }

    /// <summary>
    /// How long until the soonest open run's settle or grace period ends, plus a second, so the stop sequence moves on
    /// time instead of on the loop's next pass (TASK-051). Null when no run is waiting on either.
    /// </summary>
    private TimeSpan? NextStopStep()
    {
        var now = clock.UtcNow;
        TimeSpan? soonest = null;
        foreach (var run in db.AgentRuns.Local.Where(r => r.EndedAt == null && r.ProcessStartedAt != null))
        {
            DateTime? due = run.StopRequestedAt is { } requested
                ? run.StopForcedAt is null ? requested + options.StopGrace : null
                : run.Reported ? (run.ReportedAt ?? now) + options.ReportSettle : null;
            if (due is null && options.InputWaitsSeen.TryGetValue(run.Id, out var seen))
            {
                due = seen.SeenAt + InputWaitGrace;
            }

            if (due is { } at)
            {
                var wait = (at > now ? at - now : TimeSpan.Zero) + TimeSpan.FromSeconds(1);
                soonest = soonest is null || wait < soonest ? wait : soonest;
            }
        }

        return soonest;
    }

    private void Housekeeping(bool startup)
    {
        var open = db.AgentRuns.Where(r => r.EndedAt == null).ToList();
        if (startup)
        {
            Reconcile(open);
        }
        else
        {
            foreach (var run in open)
            {
                Step(run, clock.UtcNow);
            }
        }

        db.SaveChanges();
    }

    /// <summary>One run, one tick, in this order: a stop in progress, a reported run, an unexpected exit, the timeout.</summary>
    private void Step(AgentRun run, DateTime now)
    {
        if (RunSessions.IdentityOf(run) is not { } identity)
        {
            StepLegacy(run);
            return;
        }

        if (run.StopRequestedAt is not null)
        {
            if (!Running(identity))
            {
                Finish(run, identity);
            }
            else if (run.StopForcedAt is null && now - run.StopRequestedAt.Value >= options.StopGrace)
            {
                Force(run, identity);
            }

            return;
        }

        if (run.Reported)
        {
            if (!Running(identity))
            {
                // The agent ended by itself after reporting: nothing to stop, only the window to close.
                run.EndReason ??= AgentRunEndReason.Report;
                Finish(run, identity);
            }
            else if (now - (run.ReportedAt ?? now) >= options.ReportSettle)
            {
                RequestStop(run, identity, AgentRunEndReason.Report);
            }

            return;
        }

        if (!sessions.IsAlive(identity))
        {
            ExitedWithoutReport(run, identity, now);
            return;
        }

        if (InputWaitConfirmed(run, identity, now))
        {
            RequestStop(run, identity, AgentRunEndReason.InputWait);
            return;
        }

        if (IsTimeBound(run) && now - run.StartedAt > options.AgentTimeout)
        {
            RequestStop(run, identity, AgentRunEndReason.Timeout);
        }
    }

    /// <summary>
    /// A confirmed wait (WI-133 PD8, R6.3): a Feature run's wait marker has stood <see cref="InputWaitGrace"/>, on the
    /// engine clock from when the loop first saw it, and the run still has not reported. Operator input clears the
    /// marker and so the grace (R1.6); a marker written again since the last tick (a new write time) restarts the grace
    /// even when no tick saw it missing (PR #11 review 3). Without a marker nothing happens: silence is never a wait (R6.5).
    /// </summary>
    private bool InputWaitConfirmed(AgentRun run, SessionIdentity identity, DateTime now)
    {
        if (run.FeatureId is null || sessions.WaitRecordedAt(identity) is not { } recordedAt)
        {
            options.InputWaitsSeen.TryRemove(run.Id, out _);
            return false;
        }

        var seen = options.InputWaitsSeen.AddOrUpdate(
            run.Id,
            _ => new InputWaitSeen(recordedAt, now),
            (_, old) => old.RecordedAt == recordedAt ? old : new InputWaitSeen(recordedAt, now));
        if (now - seen.SeenAt < InputWaitGrace)
        {
            return false;
        }

        // A report that landed through the API since this tick loaded the run wins; the marker is ignored.
        db.Entry(run).Reload();
        return !run.Reported && run.EndedAt is null && run.StopRequestedAt is null;
    }

    /// <summary>
    /// Which runs the agent timeout bounds (WI-133 R6.1): every managed Feature run, attended or not, and every unattended
    /// run. Only an attended run without a Feature (WorkItem Init for a tracker sign-in) is unbounded. Operator typing
    /// does not extend it.
    /// </summary>
    public static bool IsTimeBound(AgentRun run) => !run.Attended || run.FeatureId is not null;

    /// <summary>
    /// The agent exited, or its window closed, before it reported (Spec R6.3). The run is read again first: the report
    /// may have landed through the API since this tick loaded it (R4.7). Stragglers are stopped, the script leader is
    /// left at its review prompt for the operator, and the run fails as before. Nothing here completes a run (R4.1).
    /// </summary>
    private void ExitedWithoutReport(AgentRun run, SessionIdentity identity, DateTime now)
    {
        db.Entry(run).Reload();
        if (run.Reported || run.EndedAt is not null)
        {
            if (run.FeatureId is Guid featureId && db.Features.Local.FirstOrDefault(f => f.Id == featureId) is { } tracked)
            {
                db.Entry(tracked).Reload();
            }

            if (run.EndedAt is null)
            {
                Step(run, now);
            }

            return;
        }

        if (sessions.Members(identity).Count > 0)
        {
            sessions.StopMembers(identity);
        }

        var reason = sessions.ExitRecorded(identity) ? AgentRunEndReason.Exit : AgentRunEndReason.WindowClosed;
        run.EndReason = reason;
        Close(run, AgentRunOutcome.Failed);
        LogEnded(run, identity, forced: false);
        NoteFailure(run, reason == AgentRunEndReason.Exit ? RunMessages.ExitedWithoutReport : RunMessages.WindowClosed);
    }

    /// <summary>
    /// A run started before 2.0.0-beta.13, with no identity (TASK-068). Its window is never signalled: while its own script
    /// still runs the run stays open; a report closes it with the reported outcome and leaves the window open; an exit
    /// without a report fails it as before.
    /// </summary>
    private void StepLegacy(AgentRun run)
    {
        var alive = run.ProcessId is int pid && sessions.IsLegacyScriptAlive(run.Id, pid);
        if (run.Reported)
        {
            Close(run, run.Outcome ?? AgentRunOutcome.Completed);
            run.EndReason ??= AgentRunEndReason.Report;
        }
        else if (!alive)
        {
            run.EndReason = AgentRunEndReason.Exit;
            Close(run, AgentRunOutcome.Failed);
            NoteFailure(run, RunMessages.ExitedWithoutReport);
        }
    }

    /// <summary>
    /// Startup reconcile (Spec R6.4): every open run is settled before the first new run starts. A live session from
    /// before the restart is stopped and released; a reported one closes with its outcome; a stop that was in progress
    /// finishes with its saved reason; a session whose script is gone has only its token-verified stragglers stopped.
    /// Runs with no identity are never signalled.
    /// </summary>
    private void Reconcile(IReadOnlyList<AgentRun> open)
    {
        var stopping = new List<(AgentRun Run, SessionIdentity Identity)>();
        foreach (var run in open)
        {
            if (RunSessions.IdentityOf(run) is not { } identity)
            {
                ReconcileLegacy(run);
                continue;
            }

            if (run.StopRequestedAt is not null)
            {
                stopping.Add((run, identity));
            }
            else if (run.Reported)
            {
                MarkStop(run, AgentRunEndReason.Report);
                stopping.Add((run, identity));
            }
            else if (sessions.IsAlive(identity))
            {
                MarkStop(run, AgentRunEndReason.Restart);
                stopping.Add((run, identity));
            }
            else
            {
                if (sessions.Members(identity).Count > 0)
                {
                    sessions.ForceStop(identity);
                }

                sessions.CloseWindow(identity);
                run.EndReason = AgentRunEndReason.Restart;
                Close(run, AgentRunOutcome.Released);
                LogEnded(run, identity, forced: false);
                NoteOnFeature(run, RunMessages.ReleasedAfterRestart, block: false);
            }
        }

        db.SaveChanges();
        StopInline(stopping);
        CloseLingeringWindows();
    }

    private void ReconcileLegacy(AgentRun run)
    {
        if (run.ProcessId is int pid && sessions.IsLegacyScriptAlive(run.Id, pid))
        {
            if (run.Reported)
            {
                Close(run, run.Outcome ?? AgentRunOutcome.Completed);
                run.EndReason ??= AgentRunEndReason.Report;
            }

            return;
        }

        if (run.Reported)
        {
            Close(run, run.Outcome ?? AgentRunOutcome.Completed);
            run.EndReason ??= AgentRunEndReason.Report;
            return;
        }

        run.EndReason = AgentRunEndReason.Restart;
        Close(run, AgentRunOutcome.Released);
        NoteOnFeature(run, RunMessages.ReleasedAfterRestart, block: false);
    }

    /// <summary>
    /// Runs the whole stop sequence now, for operator actions, shutdown and restart: every session is asked to stop, those
    /// still running after the grace period are forced, then each window is closed and each run closed.
    /// </summary>
    private void StopInline(IReadOnlyList<(AgentRun Run, SessionIdentity Identity)> runs, TimeSpan? grace = null)
    {
        if (runs.Count == 0)
        {
            return;
        }

        foreach (var (run, identity) in runs)
        {
            Signal(run, identity);
        }

        var deadline = clock.UtcNow + (grace is { } shorter && shorter < options.StopGrace ? shorter : options.StopGrace);
        while (runs.Any(r => Running(r.Identity)) && clock.UtcNow < deadline)
        {
            options.Pause(InlinePoll);
        }

        var left = new List<(AgentRun Run, SessionIdentity Identity, bool Forced)>();
        foreach (var (run, identity) in runs)
        {
            db.Entry(run).Reload();
            var forced = Running(identity);
            if (forced || run.EndedAt is null)
            {
                left.Add((run, identity, forced));
            }
        }

        // The session calls run in parallel (code review round 2, nit 4): on macOS each force and window close takes
        // seconds, and one after another they outran the shutdown's force reserve beyond about five sessions. They only
        // touch processes and markers; the database work and the logging stay on this thread.
        var errors = new (Exception? Force, Exception? Window)[left.Count];
        Parallel.For(0, left.Count, i =>
        {
            var (run, identity, forced) = left[i];
            if (forced)
            {
                errors[i].Force = Try(() => sessions.ForceStop(identity));
            }

            if (run.EndedAt is null)
            {
                errors[i].Window = Try(() => sessions.CloseWindow(identity));
            }
        });

        for (var i = 0; i < left.Count; i++)
        {
            var (run, identity, forced) = left[i];
            if (forced)
            {
                LogForced(run, identity, errors[i].Force);
            }

            if (run.EndedAt is null)
            {
                Finish(run, identity, windowClosed: true, windowError: errors[i].Window);
            }
        }
    }

    private static string? TryRead(Func<string?> read)
    {
        try
        {
            return read();
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static Exception? Try(Action action)
    {
        try
        {
            action();
            return null;
        }
        catch (Exception exception)
        {
            return exception;
        }
    }

    private bool Running(SessionIdentity identity) => sessions.IsAlive(identity) || sessions.Members(identity).Count > 0;

    /// <summary>Saves the stop request and its reason in one save, before any signal (Spec R4.6).</summary>
    private void MarkStop(AgentRun run, AgentRunEndReason reason)
    {
        run.StopRequestedAt = clock.UtcNow;
        run.EndReason = reason;
        validations?.Cancel(run.Id, reason == AgentRunEndReason.Timeout);
    }

    private void RequestStop(AgentRun run, SessionIdentity identity, AgentRunEndReason reason)
    {
        MarkStop(run, reason);
        db.SaveChanges();
        Signal(run, identity);
    }

    private void Signal(AgentRun run, SessionIdentity identity)
    {
        _log.Log(LogLevel.Information, "Automation", "session", $"Stop requested for {run.Kind} run {run.Id} ({run.EndReason}); script PID {identity.LeaderPid}.",
            relatedIds: RunIds(run));
        try
        {
            sessions.RequestStop(identity);
        }
        catch (Exception exception)
        {
            _log.Log(LogLevel.Warning, "Automation", "session", $"The stop request for run {run.Id} failed: {exception.Message}", relatedIds: RunIds(run));
        }
    }

    private void Force(AgentRun run, SessionIdentity identity) => LogForced(run, identity, Try(() => sessions.ForceStop(identity)));

    /// <summary>Records a forced stop that already ran, with the error it raised, if any.</summary>
    private void LogForced(AgentRun run, SessionIdentity identity, Exception? error)
    {
        _log.Log(LogLevel.Warning, "Automation", "session",
            $"{run.Kind} run {run.Id} did not stop within {options.StopGrace.TotalSeconds:0} s; DevCraft forced it (script PID {identity.LeaderPid}).",
            relatedIds: RunIds(run));
        if (error is not null)
        {
            _log.Log(LogLevel.Warning, "Automation", "session", $"The forced stop of run {run.Id} failed: {error.Message}", relatedIds: RunIds(run));
        }

        run.StopForcedAt = clock.UtcNow;
    }

    /// <summary>The session is over: close its window, then the run, with the outcome its stop reason maps to.</summary>
    private void Finish(AgentRun run, SessionIdentity identity, bool windowClosed = false, Exception? windowError = null)
    {
        // Read before the run closes, which removes the markers (TASK-040).
        var lastMessage = run.EndReason == AgentRunEndReason.InputWait ? TryRead(() => sessions.LastMessage(identity)) : null;

        if (!windowClosed)
        {
            windowError = Try(() => sessions.CloseWindow(identity));
        }

        if (windowError is not null)
        {
            _log.Log(LogLevel.Warning, "Automation", "session", $"The window of run {run.Id} could not be closed: {windowError.Message}", relatedIds: RunIds(run));
        }

        var outcome = OutcomeFor(run);
        Close(run, outcome);
        LogEnded(run, identity, run.StopForcedAt is not null);
        switch (run.EndReason)
        {
            case AgentRunEndReason.Timeout when outcome == AgentRunOutcome.TimedOut:
                NoteFailure(run, RunMessages.TimedOut(options.AgentTimeout));
                break;
            case AgentRunEndReason.InputWait when outcome == AgentRunOutcome.Failed:
                // A StepAgent blocks, a resolver escalates, a review comments (R6.3, R1.7): NoteFailure's rules.
                NoteFailure(run, RunMessages.InputWait(LastMessageSanitizer.Sanitize(lastMessage, [options.ApiToken])));
                break;
            case AgentRunEndReason.Cancel:
                NoteOnFeature(run, RunMessages.Canceled, block: false);
                break;
            case AgentRunEndReason.ServiceStop when outcome == AgentRunOutcome.Released:
                NoteOnFeature(run, RunMessages.ServiceStopped, block: false);
                break;
            case AgentRunEndReason.Restart when outcome == AgentRunOutcome.Released:
                NoteOnFeature(run, RunMessages.ServiceRestarted, block: false);
                break;
        }
    }

    /// <summary>
    /// The one mapping from a stop reason to the closing outcome (Spec R4.6). A run that reported keeps its reported
    /// outcome whatever stopped it, except an operator cancel.
    /// </summary>
    public static AgentRunOutcome OutcomeFor(AgentRun run) => run.EndReason switch
    {
        AgentRunEndReason.Cancel => AgentRunOutcome.Canceled,
        _ when run.Reported => run.Outcome ?? AgentRunOutcome.Completed,
        AgentRunEndReason.Timeout => AgentRunOutcome.TimedOut,
        AgentRunEndReason.ServiceStop or AgentRunEndReason.Restart => AgentRunOutcome.Released,
        AgentRunEndReason.InputWait => AgentRunOutcome.Failed,
        AgentRunEndReason.Report => run.Outcome ?? AgentRunOutcome.Completed,
        _ => AgentRunOutcome.Failed,
    };

    /// <summary>
    /// Failed runs whose script still waits at its review prompt, closed in the last ten minutes: on shutdown and restart
    /// their windows are closed and only the verified leader is ended, so no DevCraft window is left behind (TASK-069).
    /// </summary>
    private void CloseLingeringWindows()
    {
        var since = clock.UtcNow - TerminalScripts.ReviewWait;
        var failed = db.AgentRuns.Where(r => r.EndedAt != null && r.EndedAt >= since && r.Outcome == AgentRunOutcome.Failed
                                             && r.EndReason == AgentRunEndReason.Exit && r.ProcessStartedAt != null)
            .ToList();
        foreach (var run in failed)
        {
            if (RunSessions.IdentityOf(run) is { } identity && sessions.LeaderAlive(identity))
            {
                sessions.StopLeader(identity);
                sessions.CloseWindow(identity);
            }
        }
    }

    private void LogEnded(AgentRun run, SessionIdentity identity, bool forced)
    {
        var capability = TerminalCatalog.CloseOf(TerminalCommand.Current, identity.TerminalId);
        _log.Log(run.Outcome is AgentRunOutcome.Completed or AgentRunOutcome.Blocked or AgentRunOutcome.Released or AgentRunOutcome.Canceled ? LogLevel.Information : LogLevel.Warning,
            "Automation", "session",
            $"{run.Kind} run {run.Id} ended: {run.Outcome} ({run.EndReason}), {(forced ? "forced" : "graceful")} stop, window close {capability} (terminal '{identity.TerminalId}', script PID {identity.LeaderPid}, session {identity.SessionId?.ToString() ?? "n/a"}).",
            relatedIds: RunIds(run));
    }
}
