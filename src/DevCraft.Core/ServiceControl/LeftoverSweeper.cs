using DevCraft.Core.Automation;

namespace DevCraft.Core.ServiceControl;

/// <summary>
/// Finds and ends service processes of one install folder that no service manager owns (WI-160 R1 to R4). Agents'
/// <c>mcp</c> servers run from the same executable and are left alone, and so is every other program. Only single processes
/// are ended, never a tree, and all leftovers share the same waits.
/// </summary>
public sealed class LeftoverSweeper(IProcessTable table, ILeftoverTerminator terminator, WaitClock? clock = null, int? callerPid = null)
{
    public static readonly TimeSpan GracefulWait = TimeSpan.FromSeconds(10);

    public static readonly TimeSpan ForcedWait = TimeSpan.FromSeconds(5);

    private const string ListUnreadable = "The process list could not be read, so it is not known whether a devcraft-service process is still running.";

    private readonly WaitClock _clock = clock ?? new WaitClock();
    private readonly int _caller = callerPid ?? Environment.ProcessId;

    public static LeftoverSweeper ForCurrentPlatform(ServicePaths paths, IProcessTable table) =>
        new(table, OperatingSystem.IsWindows()
            ? new WindowsLeftoverTerminator(new OwnServiceGracefulStop(paths, new HttpServiceHealth(), new ApiGracefulStop(paths.ApiPort, paths.DataFolder)))
            : new UnixLeftoverTerminator(table));

    public SweepResult Sweep(string serviceExecutable)
    {
        var match = ServiceExecutableMatch.For(serviceExecutable);
        if (Candidates(match) is not { } found)
        {
            return new SweepResult([], ListUnreadable);
        }

        var outcomes = new SortedDictionary<int, SweepOutcome>();
        var leftovers = Identify(found, outcomes);
        End(leftovers, match, outcomes);

        if (Candidates(match) is not { } left)
        {
            return new SweepResult(Processes(outcomes), ListUnreadable);
        }

        foreach (var process in leftovers.Where(l => left.Any(p => IsSame(p, l))))
        {
            outcomes[process.Pid] = SweepOutcome.Remaining;
        }

        // Anything that appeared since the first look: only its arguments are still unknown.
        var appeared = left.Where(p => !found.Any(f => IsSame(p, f))).ToList();
        foreach (var process in Identify(appeared, outcomes))
        {
            outcomes[process.Pid] = SweepOutcome.Remaining;
        }

        return SweepResult.Of(Processes(outcomes));
    }

    private void End(List<ProcessEntry> leftovers, ServiceExecutableMatch match, SortedDictionary<int, SweepOutcome> outcomes)
    {
        foreach (var process in leftovers)
        {
            outcomes[process.Pid] = SweepOutcome.Graceful;
        }

        // Not Any(): every leftover must be asked.
        var asked = leftovers.Count(process => IsStill(process, match) && terminator.RequestStop(process.Pid));
        if (asked > 0)
        {
            _clock.Until(() => AllGone(leftovers), GracefulWait);
        }

        var stubborn = leftovers.Where(process => IsStill(process, match)).ToList();
        foreach (var process in stubborn)
        {
            outcomes[process.Pid] = SweepOutcome.Forced;
            terminator.Force(process.Pid);
        }

        if (stubborn.Count > 0)
        {
            _clock.Until(() => AllGone(stubborn), ForcedWait);
        }
    }

    /// <summary>
    /// This user's processes that run the executable, without the caller. Null when the list is not usable: a list without
    /// the caller itself is not a real one (<c>ps</c> could not start), and an empty one would look like success.
    /// </summary>
    private List<ProcessEntry>? Candidates(ServiceExecutableMatch match) =>
        List()?.Where(p => p.Pid != _caller && p.Uid == table.CurrentUid && match.Matches(table.ExecutablePath(p.Pid))).ToList();

    private IReadOnlyList<ProcessEntry>? List()
    {
        var all = table.List();
        return all.Any(p => p.Pid == _caller) ? all : null;
    }

    /// <summary>The leftovers among the candidates: <c>mcp</c> servers are dropped, and one that cannot be told apart is only recorded.</summary>
    private List<ProcessEntry> Identify(List<ProcessEntry> candidates, SortedDictionary<int, SweepOutcome> outcomes)
    {
        var leftovers = new List<ProcessEntry>();
        if (candidates.Count == 0)
        {
            return leftovers;
        }

        var arguments = table.Arguments(candidates.Select(p => p.Pid).ToList());
        foreach (var process in candidates)
        {
            if (arguments[process.Pid] is not { } list)
            {
                if (table.Get(process.Pid) is { } live && IsSame(live, process))
                {
                    outcomes[process.Pid] = SweepOutcome.Unidentified;
                }
            }
            else if (list.Count == 0 || !list[0].Equals("mcp", StringComparison.OrdinalIgnoreCase))
            {
                leftovers.Add(process);
            }
        }

        return leftovers;
    }

    /// <summary>An unusable list says nothing, so the wait goes on.</summary>
    private bool AllGone(List<ProcessEntry> processes) =>
        List() is { } live && !processes.Any(process => live.Any(p => IsSame(p, process)));

    /// <summary>Asked right before each signal, so a PID that was given to another program is never signalled.</summary>
    private bool IsStill(ProcessEntry process, ServiceExecutableMatch match) =>
        table.Get(process.Pid) is { } live && IsSame(live, process) && match.Matches(table.ExecutablePath(process.Pid));

    private static bool IsSame(ProcessEntry live, ProcessEntry recorded) =>
        live.Pid == recorded.Pid && (live.StartedAt - recorded.StartedAt).Duration() <= SessionOwnership.StartTimeTolerance;

    private static List<SweptProcess> Processes(SortedDictionary<int, SweepOutcome> outcomes) =>
        outcomes.Select(o => new SweptProcess(o.Key, o.Value)).ToList();
}
