using DevCraft.Core.ServiceControl;

namespace DevCraft.Core.Tests.ServiceControl;

/// <summary>Time that passes only when the code under test waits, with things that happen at a set moment.</summary>
internal sealed class FakeWaitClock
{
    private readonly List<(TimeSpan At, Action Action)> _planned = [];

    public TimeSpan Now { get; private set; }

    public WaitClock Clock => new(() => Now, Pass);

    public void At(double seconds, Action action) => _planned.Add((TimeSpan.FromSeconds(seconds), action));

    public void Pass(TimeSpan by)
    {
        Now += by;
        foreach (var due in _planned.Where(p => p.At <= Now).ToList())
        {
            _planned.Remove(due);
            due.Action();
        }
    }
}
