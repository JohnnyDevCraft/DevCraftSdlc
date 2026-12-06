using DevCraft.Core.ManagerSync;

namespace DevCraft.Core.Tests.ManagerSync;

/// <summary>A sync cycle that answers from a script, records each call and how many ran at once, and can be held open.</summary>
internal sealed class ScriptedManagerSyncCycle : IManagerSyncCycle
{
    private readonly Lock _lock = new();
    private readonly List<bool> _calls = [];
    private int _running;

    /// <summary>The result for the n-th call (0-based).</summary>
    public Func<int, ManagerSyncCycleResult> Results { get; set; } = _ => ManagerSyncCycleResult.Succeeded();

    /// <summary>When set, every cycle waits for it before returning.</summary>
    public TaskCompletionSource? Hold { get; set; }

    public int MaxConcurrent { get; private set; }

    /// <summary>The <c>reconcile</c> flag of each call.</summary>
    public IReadOnlyList<bool> Calls
    {
        get
        {
            lock (_lock)
            {
                return [.. _calls];
            }
        }
    }

    public async Task<ManagerSyncCycleResult> RunAsync(bool reconcile, CancellationToken cancellationToken)
    {
        int index;
        lock (_lock)
        {
            index = _calls.Count;
            _calls.Add(reconcile);
            _running++;
            MaxConcurrent = Math.Max(MaxConcurrent, _running);
        }

        try
        {
            if (Hold is { } hold)
            {
                await hold.Task.WaitAsync(cancellationToken);
            }

            return Results(index);
        }
        finally
        {
            lock (_lock)
            {
                _running--;
            }
        }
    }
}
