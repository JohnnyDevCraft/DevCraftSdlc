using System.Collections.Concurrent;
using DevCraft.Core.Automation;

namespace DevCraft.Service.Tests;

/// <summary>
/// Records agent launches instead of opening terminals, and acts as their session control: every recorded session stays
/// alive until it is stopped. Service tests never open a real window.
/// </summary>
public sealed class RecordingAgentLauncher : IAgentLauncher, ISessionControl
{
    private static readonly DateTime StartTime = new(2026, 12, 1, 11, 0, 0, DateTimeKind.Utc);
    private int _nextPid = 50_000;
    private readonly ConcurrentDictionary<int, bool> _alive = new();

    public ConcurrentQueue<AgentLaunch> Launches { get; } = new();

    /// <summary>Every session call in order, with the run it named.</summary>
    public ConcurrentQueue<(string Call, Guid RunId)> Calls { get; } = new();

    /// <summary>PIDs whose agent ignores a graceful stop; only a forced stop ends them.</summary>
    public ConcurrentDictionary<int, bool> IgnoreStop { get; } = new();

    /// <summary>Runs inside a graceful stop request, for tests that act while a session is stopping.</summary>
    public Action<SessionIdentity>? OnRequestStop { get; set; }

    public SessionIdentity Start(AgentLaunch launch)
    {
        Launches.Enqueue(launch);
        var pid = Interlocked.Increment(ref _nextPid);
        _alive[pid] = true;
        return new SessionIdentity(launch.RunId, pid, StartTime.AddSeconds(pid), pid, "gnome-terminal", null);
    }

    public bool IsAlive(int processId) => _alive.ContainsKey(processId);

    public void Release(SessionIdentity identity) => Calls.Enqueue(("Release", identity.RunId));

    public void Abort(SessionIdentity identity) => Calls.Enqueue(("Abort", identity.RunId));

    public bool IsAlive(SessionIdentity identity) => _alive.ContainsKey(identity.LeaderPid);

    public bool LeaderAlive(SessionIdentity identity) => _alive.ContainsKey(identity.LeaderPid);

    public bool ExitRecorded(SessionIdentity identity) => false;

    public IReadOnlyList<int> Members(SessionIdentity identity) => [];

    public void RequestStop(SessionIdentity identity)
    {
        Calls.Enqueue(("RequestStop", identity.RunId));
        OnRequestStop?.Invoke(identity);
        if (!IgnoreStop.ContainsKey(identity.LeaderPid))
        {
            _alive.TryRemove(identity.LeaderPid, out _);
        }
    }

    public void ForceStop(SessionIdentity identity)
    {
        Calls.Enqueue(("ForceStop", identity.RunId));
        _alive.TryRemove(identity.LeaderPid, out _);
    }

    public void StopMembers(SessionIdentity identity) => Calls.Enqueue(("StopMembers", identity.RunId));

    public void StopLeader(SessionIdentity identity) => Calls.Enqueue(("StopLeader", identity.RunId));

    public void CloseWindow(SessionIdentity identity) => Calls.Enqueue(("CloseWindow", identity.RunId));

    public bool IsLegacyScriptAlive(Guid runId, int processId) => false;

    /// <summary>Ends a session as if its agent exited by itself.</summary>
    public void Stop(int processId) => _alive.TryRemove(processId, out _);

    public void Clear()
    {
        Launches.Clear();
        _alive.Clear();
    }
}
