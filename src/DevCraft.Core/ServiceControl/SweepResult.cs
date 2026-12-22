namespace DevCraft.Core.ServiceControl;

/// <summary>What the sweep found. <see cref="Error"/> names every process that is still there, or why the sweep could not look.</summary>
public sealed record SweepResult(IReadOnlyList<SweptProcess> Processes, string? Error = null)
{
    public bool Ok => Error is null;

    public static SweepResult Of(IReadOnlyList<SweptProcess> processes)
    {
        var problems = new List<string>();
        if (Pids(processes, SweepOutcome.Remaining) is { } remaining)
        {
            problems.Add($"devcraft-service is still running and could not be stopped (PID {remaining}).");
        }

        if (Pids(processes, SweepOutcome.Unidentified) is { } unidentified)
        {
            problems.Add($"devcraft-service was left running because its arguments could not be read and it may serve an open agent (PID {unidentified}).");
        }

        return new SweepResult(processes, problems.Count == 0 ? null : string.Join(" ", problems));
    }

    private static string? Pids(IReadOnlyList<SweptProcess> processes, SweepOutcome outcome)
    {
        var pids = processes.Where(p => p.Outcome == outcome).Select(p => p.Pid).ToList();
        return pids.Count == 0 ? null : string.Join(", ", pids);
    }
}
