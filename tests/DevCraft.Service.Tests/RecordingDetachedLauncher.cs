using DevCraft.Core.Launching;

namespace DevCraft.Service.Tests;

/// <summary>Launches are recorded, never started (WI-143): no test opens VS Code or a terminal window.</summary>
public sealed class RecordingDetachedLauncher : IDetachedLauncher
{
    private readonly List<DetachedLaunch> _launches = [];

    public IReadOnlyList<DetachedLaunch> Launches
    {
        get
        {
            lock (_launches)
            {
                return [.. _launches];
            }
        }
    }

    public LaunchResult Start(DetachedLaunch launch)
    {
        lock (_launches)
        {
            _launches.Add(launch);
        }

        return new LaunchResult(true, "recorded");
    }

    public void Clear()
    {
        lock (_launches)
        {
            _launches.Clear();
        }
    }
}
