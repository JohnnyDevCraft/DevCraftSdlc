using DevCraft.Core.Domain;

namespace DevCraft.Core.Automation;

/// <summary>Moves a session identity onto an <see cref="AgentRun"/> row and back (Spec R5.1).</summary>
public static class RunSessions
{
    /// <summary>Stores the identity's PID, start time, session id, terminal and window handle on the run.</summary>
    public static void Store(AgentRun run, SessionIdentity identity)
    {
        run.ProcessId = identity.LeaderPid;
        run.ProcessStartedAt = identity.LeaderStartedAt;
        run.SessionId = identity.SessionId;
        run.TerminalId = identity.TerminalId;
        run.WindowHandle = identity.WindowHandle;
    }

    /// <summary>
    /// The run's session identity, or null for a run that never recorded one: a launch that failed, or a run started
    /// before 2.0.0-beta.13 (no start time). A run with no identity owns nothing and is never signalled.
    /// </summary>
    public static SessionIdentity? IdentityOf(AgentRun run) =>
        run.ProcessId is int pid && run.ProcessStartedAt is not null
            ? new SessionIdentity(run.Id, pid, run.ProcessStartedAt, run.SessionId, run.TerminalId, run.WindowHandle)
            : null;
}
