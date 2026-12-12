using DevCraft.Core.Domain;

namespace DevCraft.Core.Workflow;

/// <summary>
/// Chooses the log entries an assignment must read (WI-132 R3.3-R3.11). It works on metadata only and leans toward
/// including too much: every unresolved Comment and Block is always required, whatever its age (C3), and the
/// iteration boundary only decides which resolved entries still count as context.
/// </summary>
public static class RequiredLogSelector
{
    /// <summary>What the run is doing, which decides the context it gets beyond unresolved feedback.</summary>
    public enum Assignment
    {
        /// <summary>Discovery to Analysis, including a step resumed after a block.</summary>
        Step,
        Implementation,
        Review,
        Blocked,
    }

    /// <summary>The metadata of one log entry; <see cref="Sequence"/> orders the log.</summary>
    public sealed record LogFacts(Guid Id, long Sequence, LogType Type, FeatureStatus Status, int? Iteration, DateTime? LogDate, DateTime? ResolvedAt);

    /// <summary>The facts of one agent run that decide where the last completed implementation cycle was.</summary>
    public sealed record RunFacts(AgentRunKind Kind, FeatureStatus? Status, AgentRunOutcome? Outcome, bool Reported, DateTime StartedAt, int? Iteration);

    /// <summary>The assignment a run, or a request with no run, gets from the Feature's status (R1.9, R3.6).</summary>
    public static Assignment For(AgentRunKind? kind, FeatureStatus status) => kind switch
    {
        AgentRunKind.Review or AgentRunKind.BuildTest => Assignment.Review,
        AgentRunKind.Blocked => Assignment.Blocked,
        _ => status switch
        {
            FeatureStatus.Implementation => Assignment.Implementation,
            FeatureStatus.Approval => Assignment.Review,
            FeatureStatus.Blocked => Assignment.Blocked,
            _ => Assignment.Step,
        },
    };

    /// <summary>The required entries' IDs, newest first.</summary>
    public static IReadOnlyList<Guid> Select(FeatureStatus status, int? iteration, IReadOnlyList<LogFacts> logs, IReadOnlyList<RunFacts> runs, Assignment assignment)
    {
        var ordered = logs.OrderBy(l => l.Sequence).ToList();
        var selected = new HashSet<Guid>(ordered.Where(l => l.Type is LogType.Comment or LogType.Block && l.ResolvedAt is null).Select(l => l.Id));

        switch (assignment)
        {
            case Assignment.Step:
                // Every entry written since the current step started: after the previous step's completion (A5). A
                // block that paused this step and its answers fall inside it.
                var lastComplete = ordered.LastOrDefault(l => l.Type == LogType.Complete);
                selected.UnionWith(ordered.Where(l => lastComplete is null || l.Sequence > lastComplete.Sequence).Select(l => l.Id));
                break;

            case Assignment.Blocked:
                selected.UnionWith(BlockedContext(ordered));
                break;

            case Assignment.Implementation:
            case Assignment.Review:
                selected.UnionWith(CycleContext(ordered, runs, iteration, assignment == Assignment.Review));
                break;
        }

        return ordered.Where(l => selected.Contains(l.Id)).OrderByDescending(l => l.Sequence).Select(l => l.Id).ToList();
    }

    /// <summary>The latest block and everything after it, and each earlier block with the answers that followed it (R3.6).</summary>
    private static IEnumerable<Guid> BlockedContext(List<LogFacts> ordered)
    {
        var latest = ordered.FindLastIndex(l => l.Type == LogType.Block);
        if (latest < 0)
        {
            return ordered.Select(l => l.Id); // no block on record: the conservative answer is everything
        }

        var result = ordered.Skip(latest).Select(l => l.Id).ToList();
        for (var i = 0; i < latest; i++)
        {
            if (ordered[i].Type != LogType.Block)
            {
                continue;
            }

            result.Add(ordered[i].Id);
            for (var j = i + 1; j < latest && ordered[j].Status == FeatureStatus.Blocked; j++)
            {
                result.Add(ordered[j].Id);
            }
        }

        return result;
    }

    /// <summary>
    /// Entries created in the previous completed cycle or the current one (R3.3, R3.4, A6). The previous completed cycle
    /// is the latest earlier iteration an agent reported complete; failed or unreported runs and manual moves do not
    /// count. A review also gets every entry resolved during the current iteration (R3.11). With the iteration unknown,
    /// everything since the last agent-reported completed implementation run (R3.2, A3).
    /// </summary>
    private static IEnumerable<Guid> CycleContext(List<LogFacts> ordered, IReadOnlyList<RunFacts> runs, int? iteration, bool review)
    {
        var completed = runs.Where(r => r.Kind == AgentRunKind.StepAgent && r.Status == FeatureStatus.Implementation
                                        && r.Outcome == AgentRunOutcome.Completed && r.Reported).ToList();
        if (iteration is not { } current)
        {
            var last = completed.OrderByDescending(r => r.StartedAt).FirstOrDefault();
            return last is null
                ? ordered.Select(l => l.Id)
                : ordered.Where(l => l.LogDate is null || l.LogDate >= last.StartedAt).Select(l => l.Id);
        }

        var previous = completed.Where(r => r.Iteration < current).Select(r => r.Iteration!.Value).DefaultIfEmpty(1).Max();
        var window = ordered.Where(l => l.Iteration >= previous && l.Iteration <= current).Select(l => l.Id).ToList();
        if (review)
        {
            var start = ordered.Where(l => l.Iteration == current).Select(l => l.LogDate).Min();
            if (start is not null)
            {
                window.AddRange(ordered.Where(l => l.ResolvedAt >= start).Select(l => l.Id));
            }
        }

        return window;
    }
}
