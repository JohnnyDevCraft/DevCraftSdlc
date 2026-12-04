using System.Collections.Concurrent;
using DevCraft.Core.Automation;

namespace DevCraft.Service.Tests;

/// <summary>Records agent launches instead of starting processes; every recorded process stays alive until stopped.</summary>
public sealed class RecordingAgentLauncher : IAgentLauncher
{
    private int _nextPid = 50_000;
    private readonly ConcurrentDictionary<int, bool> _alive = new();

    public ConcurrentQueue<AgentLaunch> Launches { get; } = new();

    public int Start(AgentLaunch launch)
    {
        Launches.Enqueue(launch);
        var pid = Interlocked.Increment(ref _nextPid);
        _alive[pid] = true;
        return pid;
    }

    public bool IsAlive(int processId) => _alive.ContainsKey(processId);

    public void Stop(int processId) => _alive.TryRemove(processId, out _);

    public void Clear()
    {
        Launches.Clear();
        _alive.Clear();
    }
}
