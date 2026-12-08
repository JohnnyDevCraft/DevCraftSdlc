namespace DevCraft.Core.Automation;

/// <summary>
/// Finds, checks, stops and closes exactly one tracked run's terminal session (Spec R5). Every operation acts only on
/// processes the identity owns (<see cref="SessionOwnership"/> on Unix, the run's Job Object on Windows); a terminal
/// program, an AI Assistance window or any unrelated process is never signalled.
/// </summary>
public interface ISessionControl
{
    /// <summary>Lets the supervisor script start the agent (writes <c>.go</c>), after the identity is persisted (R5.7).</summary>
    void Release(SessionIdentity identity);

    /// <summary>Tells the supervisor script to exit without starting the agent (writes <c>.abort</c>).</summary>
    void Abort(SessionIdentity identity);

    /// <summary>The agent is still running: no exit marker, and the script leader is verified by PID and start time.</summary>
    bool IsAlive(SessionIdentity identity);

    /// <summary>The script leader itself is still running and verified, whether or not its agent has exited.</summary>
    bool LeaderAlive(SessionIdentity identity);

    /// <summary>The supervisor script wrote the agent's exit marker (<c>.exit</c>). A liveness signal only (R4.4).</summary>
    bool ExitRecorded(SessionIdentity identity);

    /// <summary>Owned processes other than the script leader: the agent and anything it left behind.</summary>
    IReadOnlyList<int> Members(SessionIdentity identity);

    /// <summary>Graceful stop: writes <c>.stop</c> and sends SIGTERM to owned members (Windows: the script ends the agent).</summary>
    void RequestStop(SessionIdentity identity);

    /// <summary>Forced stop: kills surviving members, then the verified leader if it is still alive.</summary>
    void ForceStop(SessionIdentity identity);

    /// <summary>
    /// Stops owned stragglers but never the leader (TERM, then KILL after the grace period), so a script waiting at its
    /// review prompt after an unexpected exit is left for the operator to read (R5.5).
    /// </summary>
    void StopMembers(SessionIdentity identity);

    /// <summary>Ends the verified leader only (TERM); used for a failed run's window left at its review prompt (TASK-069).</summary>
    void StopLeader(SessionIdentity identity);

    /// <summary>
    /// Closes the run's own window once its session is over: lets a waiting script exit, and for terminals that keep their
    /// windows (macOS Terminal, iTerm2) closes only the window with the run's tty. Failures are logged, never escalated.
    /// </summary>
    void CloseWindow(SessionIdentity identity);

    /// <summary>
    /// When the run's Claude Code hooks wrote the wait marker (<c>.wait</c>) that stands now, or null when there is none:
    /// the agent sits at its prompt. Operator input or agent activity removes it. A signal only; the engine acts on it
    /// after the input-wait grace, restarted whenever this time changes (WI-133 R6.3, PD8; PR #11 review 3). Null by
    /// default for sessions with no verified signal.
    /// </summary>
    DateTime? WaitRecordedAt(SessionIdentity identity) => null;

    /// <summary>The agent's last message as its Stop hook recorded it (<c>.last</c>), unsanitized; null when none.</summary>
    string? LastMessage(SessionIdentity identity) => null;

    /// <summary>Removes the run's wait and last-message markers when the run closes (WI-133 TASK-040).</summary>
    void ClearWaitMarkers(SessionIdentity identity)
    {
    }

    /// <summary>
    /// A run recorded before 2.0.0-beta.13 (no identity) whose PID is alive and still runs that run's own script
    /// (<c>&lt;runId&gt;.sh</c>, <c>.command</c> or <c>.ps1</c>). Such a window is kept and never signalled (TASK-068).
    /// </summary>
    bool IsLegacyScriptAlive(Guid runId, int processId);
}
