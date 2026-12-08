using System.Collections.Concurrent;
using DevCraft.Core.Logging;
using Microsoft.Extensions.Logging;

namespace DevCraft.Core.Automation;

/// <summary>
/// Session control on Linux and macOS (Spec R5.2, R5.3): signals only the processes <see cref="SessionOwnership"/> says
/// the run owns, one by one. It never signals a process group, never kills a process tree by PID, and never touches a
/// terminal program. A signal the system refuses (EPERM) is logged and not retried more forcefully.
/// </summary>
/// <param name="windowCloser">Closes a macOS Terminal or iTerm2 window by tty; null on Linux, where windows close on exit.</param>
public sealed class UnixSessionControl(
    string runLogFolder,
    IProcessTable table,
    TimeSpan grace,
    IServiceActivityLog? log = null,
    Action<TimeSpan>? sleep = null,
    IWindowCloser? windowCloser = null) : ISessionControl
{
    private static readonly TimeSpan Poll = TimeSpan.FromMilliseconds(200);
    private static readonly TimeSpan LeaderWait = TimeSpan.FromSeconds(1);

    private readonly IServiceActivityLog _log = log ?? NullServiceActivityLog.Instance;
    private readonly Action<TimeSpan> _sleep = sleep ?? Thread.Sleep;

    /// <summary>
    /// Runs whose verified leader this service saw alive, so their tty still belonged to them (security review round 2
    /// #1). macOS hands a freed tty to the next window, so a tty is closed only for these runs, once.
    /// </summary>
    private readonly ConcurrentDictionary<Guid, byte> _heldTty = new();

    private SessionMarkers Markers(SessionIdentity identity) => SessionMarkers.For(runLogFolder, identity.RunId);

    public void Release(SessionIdentity identity) => SessionMarkers.Touch(Markers(identity).Go);

    public void Abort(SessionIdentity identity) => SessionMarkers.Touch(Markers(identity).Abort);

    public bool IsAlive(SessionIdentity identity) => !File.Exists(Markers(identity).Exit) && LeaderAlive(identity);

    public bool LeaderAlive(SessionIdentity identity) => Leader(identity) is not null;

    public bool ExitRecorded(SessionIdentity identity) => File.Exists(Markers(identity).Exit);

    public DateTime? WaitRecordedAt(SessionIdentity identity) =>
        Markers(identity).Wait is var wait && File.Exists(wait) ? File.GetLastWriteTimeUtc(wait) : null;

    public string? LastMessage(SessionIdentity identity) => Markers(identity).ReadLastMessage();

    public void ClearWaitMarkers(SessionIdentity identity) => Markers(identity).ClearWait();

    public IReadOnlyList<int> Members(SessionIdentity identity) =>
        SessionOwnership.Owned(identity, table).Where(p => p.Pid != identity.LeaderPid).Select(p => p.Pid).ToList();

    public void RequestStop(SessionIdentity identity)
    {
        Leader(identity);
        SessionMarkers.Touch(Markers(identity).Stop);
        SignalAll(identity, Members(identity), UnixSignals.Terminate);
    }

    public void ForceStop(SessionIdentity identity)
    {
        Leader(identity);
        SessionMarkers.Touch(Markers(identity).Stop);
        SignalAll(identity, Members(identity), UnixSignals.Kill);
        if (!WaitForLeader(identity, LeaderWait))
        {
            return;
        }

        SignalLeader(identity, UnixSignals.Terminate);
        if (WaitForLeader(identity, LeaderWait))
        {
            SignalLeader(identity, UnixSignals.Kill);
        }
    }

    public void StopMembers(SessionIdentity identity)
    {
        Leader(identity);
        SignalAll(identity, Members(identity), UnixSignals.Terminate);
        var waited = TimeSpan.Zero;
        while (Members(identity).Count > 0 && waited < grace)
        {
            _sleep(Poll);
            waited += Poll;
        }

        SignalAll(identity, Members(identity), UnixSignals.Kill);
    }

    public void StopLeader(SessionIdentity identity)
    {
        SessionMarkers.Touch(Markers(identity).Stop);
        SignalLeader(identity, UnixSignals.Terminate);
    }

    public void CloseWindow(SessionIdentity identity)
    {
        // A script waiting at its review prompt exits when it sees the stop marker; its window then closes with it.
        SessionMarkers.Touch(Markers(identity).Stop);
        if (windowCloser is null || string.IsNullOrWhiteSpace(identity.WindowHandle))
        {
            return;
        }

        // A run whose leader this service never saw alive may have lost its tty to one of the operator's own windows.
        var held = Leader(identity) is not null;
        if (!_heldTty.TryRemove(identity.RunId, out _) && !held)
        {
            _log.Log(LogLevel.Information, "Session", "close-window",
                $"Not closing window {identity.WindowHandle} of run {identity.RunId}: its script was already gone, so the tty may now belong to another window.");
            return;
        }

        // Closing a window whose process still runs would make the terminal ask the operator; wait for the script first.
        WaitForLeader(identity, TimeSpan.FromSeconds(3));
        try
        {
            windowCloser.Close(identity);
            _log.Log(LogLevel.Information, "Session", "close-window", $"Closed the window of run {identity.RunId} ({identity.TerminalId}, {identity.WindowHandle}).");
        }
        catch (Exception exception)
        {
            _log.Log(LogLevel.Warning, "Session", "close-window",
                $"Could not close the window of run {identity.RunId} ({identity.TerminalId}): {exception.Message}. The window may stay open; the session itself has ended.");
        }
    }

    public bool IsLegacyScriptAlive(Guid runId, int processId) =>
        table.Get(processId) is not null && SessionMarkers.IsScriptOf(table.CommandLine(processId), runId);

    /// <summary>The verified leader, noting that the run still holds its tty while it is alive.</summary>
    private ProcessEntry? Leader(SessionIdentity identity)
    {
        var leader = SessionOwnership.VerifiedLeader(identity, table);
        if (leader is not null && windowCloser is not null)
        {
            _heldTty.TryAdd(identity.RunId, 0);
        }

        return leader;
    }

    /// <summary>True while the verified leader is still alive after waiting up to <paramref name="limit"/>.</summary>
    private bool WaitForLeader(SessionIdentity identity, TimeSpan limit)
    {
        var waited = TimeSpan.Zero;
        while (SessionOwnership.VerifiedLeader(identity, table) is not null)
        {
            if (waited >= limit)
            {
                return true;
            }

            _sleep(Poll);
            waited += Poll;
        }

        return false;
    }

    private void SignalLeader(SessionIdentity identity, int signal)
    {
        // Re-verified right before signalling: a leader that exited and whose PID was reused is never signalled.
        if (SessionOwnership.VerifiedLeader(identity, table) is { } leader)
        {
            SignalAll(identity, [leader.Pid], signal);
        }
    }

    private void SignalAll(SessionIdentity identity, IEnumerable<int> pids, int signal)
    {
        foreach (var pid in pids)
        {
            if (!table.Signal(pid, signal) && table.Get(pid) is not null)
            {
                _log.Log(LogLevel.Warning, "Session", "signal",
                    $"Could not send signal {signal} to process {pid} of run {identity.RunId}; it is left alone.");
            }
        }
    }
}
