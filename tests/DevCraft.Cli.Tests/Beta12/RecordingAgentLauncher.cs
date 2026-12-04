using System.Collections.Concurrent;
using DevCraft.Core.Automation;

namespace DevCraft.Cli.Tests.Beta12;

/// <summary>An agent launcher that starts nothing: it records each launch and reports the process alive.</summary>
public sealed class RecordingAgentLauncher : IAgentLauncher
{
    private int _nextProcessId = 40_000;

    public ConcurrentQueue<AgentLaunch> Launches { get; } = new();

    public int Start(AgentLaunch launch)
    {
        Launches.Enqueue(launch);
        return Interlocked.Increment(ref _nextProcessId);
    }

    public bool IsAlive(int processId) => true;

    public void Stop(int processId)
    {
    }
}
