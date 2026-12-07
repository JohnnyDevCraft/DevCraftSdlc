using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Core.FeatureReads;

/// <summary>
/// Decides which log entries a run must process (WI-8 R6, D7) from persisted records: run rows and log metadata, plus
/// prefix checks on the fixed DevCraft texts (<see cref="FeatureLogMessages"/>) done in SQL. Position is log order,
/// <c>(LogDate, Id)</c>, as the database sorts it; no clock comparisons decide the boundary. When the boundary is not
/// certain, earlier review, operator, Manager and Block entries are added rather than risk dropping a finding.
/// </summary>
internal sealed class HandoffResolver(DevCraftDbContext db)
{
    public const string FirstAttempt = "first implementation attempt";

    private static readonly AgentRunOutcome?[] Unfinished = [AgentRunOutcome.Failed, AgentRunOutcome.TimedOut, AgentRunOutcome.Blocked, AgentRunOutcome.Released, AgentRunOutcome.Canceled];

    private List<HandoffRow> _rows = [];
    private HashSet<Guid> _finished = [];
    private HashSet<Guid> _pullRequests = [];
    private HashSet<Guid> _moves = [];
    private List<AgentRun> _runs = [];

    public async Task<HandoffPlan> ResolveAsync(Feature feature, AgentRun? run, CancellationToken cancellationToken)
    {
        await LoadAsync(feature.Id, cancellationToken);
        var kind = run?.Kind;
        var status = run?.Status ?? feature.Status;
        var startIndex = run is null ? -1 : RunStartIndex(run);
        var (boundary, certain, reason, extras) = (kind, status) switch
        {
            (AgentRunKind.Review, _) or (null, FeatureStatus.Approval) => ReviewScope(),
            (AgentRunKind.Blocked, _) or (null, FeatureStatus.Blocked) => BlockedScope(),
            (AgentRunKind.StepAgent or null, FeatureStatus.Implementation) => ImplementationScope(run, startIndex),
            _ => StepScope(status),
        };

        var entries = new List<HandoffEntry>();
        foreach (var index in extras)
        {
            entries.Add(new HandoffEntry(_rows[index], HandoffReasons.Of(_rows[index]), AfterStart(index, startIndex, run), BeforeBoundary: true));
        }

        // Blocked: the Block entry itself is part of the task; otherwise the boundary entry was already processed.
        var first = boundary < 0 ? 0 : kind == AgentRunKind.Blocked || (kind is null && status == FeatureStatus.Blocked) ? boundary : boundary + 1;
        for (var index = first; index < _rows.Count; index++)
        {
            if (_rows[index].Type != LogType.Start)
            {
                entries.Add(new HandoffEntry(_rows[index], HandoffReasons.Of(_rows[index]), AfterStart(index, startIndex, run), BeforeBoundary: false));
            }
        }

        var boundaryId = boundary < 0 ? (Guid?)null : _rows[boundary].Id;
        return new HandoffPlan(
            run?.Id,
            HandoffPlan.KindName(kind, status),
            boundaryId,
            certain,
            reason,
            await ReturnInstructionAsync(feature.Id, boundary, cancellationToken),
            startIndex < 0 ? null : _rows[startIndex].Id,
            _rows.Count == 0 ? null : _rows[^1].Id,
            entries);
    }

    private async Task LoadAsync(Guid featureId, CancellationToken cancellationToken)
    {
        var logs = db.FeatureLogs.AsNoTracking().Where(l => l.FeatureId == featureId);
        _rows = await LogIndexQuery.Ordered(logs, descending: false)
            .Select(l => new HandoffRow(l.Id, l.Type, l.Status, l.LogDate, l.AgentProcessId, l.AgentId, l.ReviewAgentId, l.Origin,
                l.Agent != null ? l.Agent.Name : null, l.ReviewAgent != null ? l.ReviewAgent.Name : null))
            .ToListAsync(cancellationToken);
        var implementation = logs.Where(l => l.Status == FeatureStatus.Implementation && l.Content != null);
        _finished = (await implementation.Where(l => l.Type == LogType.Comment && l.Content!.StartsWith(FeatureLogMessages.ImplementationFinishedPrefix))
            .Select(l => l.Id).ToListAsync(cancellationToken)).ToHashSet();
        _pullRequests = (await implementation.Where(l => l.Content!.StartsWith(FeatureLogMessages.PullRequestPrefix)).Select(l => l.Id).ToListAsync(cancellationToken)).ToHashSet();
        _moves = (await implementation.Where(l => l.Content!.StartsWith(FeatureLogMessages.ManualMovePrefix)).Select(l => l.Id).ToListAsync(cancellationToken)).ToHashSet();
        _runs = await db.AgentRuns.AsNoTracking().Where(r => r.FeatureId == featureId).ToListAsync(cancellationToken);
    }

    /// <summary>
    /// Implementation boundary, rules 0 to 3 (WI-8 R6.2). Rule 0 counts a previous attempt by its records (another
    /// implementation run, an Implementation Start entry, an agent's Implementation entry or a fixed implementation
    /// notice), so operator or Manager notes left while the Feature waited for its first run do not hide that it is one.
    /// </summary>
    private (int Boundary, bool Certain, string Reason, List<int> Extras) ImplementationScope(AgentRun? run, int startIndex)
    {
        var implementationRuns = _runs.Where(r => r.Kind == AgentRunKind.StepAgent && r.Status == FeatureStatus.Implementation && r.Id != run?.Id).ToList();
        var end = startIndex < 0 ? _rows.Count : startIndex;
        var earlierAttempt = _rows.Take(end).Any(r => r.Status == FeatureStatus.Implementation
            && (r.Type == LogType.Start || r.AgentId is not null || _finished.Contains(r.Id) || _pullRequests.Contains(r.Id) || _moves.Contains(r.Id)));
        if (implementationRuns.Count == 0 && !earlierAttempt)
        {
            var (stepBoundary, _, _, _) = StepScope(FeatureStatus.Implementation);
            return (stepBoundary, true, FirstAttempt, []);
        }

        var completed = implementationRuns.Where(r => r.Outcome == AgentRunOutcome.Completed && r.Reported).ToList();
        var finished = LastIndex(r => _finished.Contains(r.Id));
        if (finished >= 0 && completed.Any(r => Matches(_rows[finished], r)))
        {
            var finishedAt = _rows[finished].LogDate;
            var laterFailure = implementationRuns.FirstOrDefault(r => Unfinished.Contains(r.Outcome) && finishedAt is not null && r.StartedAt > finishedAt);
            var laterMove = Enumerable.Range(finished + 1, _rows.Count - finished - 1).Any(i => _moves.Contains(_rows[i].Id));
            if (laterFailure is null && !laterMove)
            {
                return (finished, true, "end of the latest completed implementation run", []);
            }

            var why = laterFailure is not null
                ? $"a later implementation run ended {laterFailure.Outcome} without completing"
                : "the Feature was moved out of Implementation by hand after the latest completed run";
            return (finished, false, why, Extras(finished, completed));
        }

        var fallback = LastIndex(r => _finished.Contains(r.Id) || _pullRequests.Contains(r.Id) || _moves.Contains(r.Id));
        if (fallback >= 0)
        {
            var id = _rows[fallback].Id;
            var why = _moves.Contains(id) ? "the Feature left Implementation by a manual move"
                : _pullRequests.Contains(id) ? "the latest pull request entry; no completed implementation run matches it"
                : "the latest implementation report; no completed implementation run matches it";
            return (fallback, false, why, Extras(fallback, completed));
        }

        return (-1, false, "no earlier implementation attempt was found in the log; the whole history is listed", []);
    }

    /// <summary>Review: entries since the Feature entered Approval, plus the latest implementation report.</summary>
    private (int, bool, string, List<int>) ReviewScope()
    {
        var entered = LastIndex(r => _pullRequests.Contains(r.Id) || _moves.Contains(r.Id));
        var report = LastIndex(r => _finished.Contains(r.Id));
        var extras = report >= 0 && report <= entered ? new List<int> { report } : [];
        return entered >= 0
            ? (entered, true, "entries since the Feature entered Approval", extras)
            : (-1, false, "no entry shows when the Feature entered Approval; the whole history is listed", []);
    }

    /// <summary>Blocked: the latest Block entry and every entry after it.</summary>
    private (int, bool, string, List<int>) BlockedScope()
    {
        var block = LastIndex(r => r.Type == LogType.Block);
        return block >= 0
            ? (block, true, "the latest Block entry and everything after it", [])
            : (-1, false, "no Block entry was found; the whole history is listed", []);
    }

    /// <summary>Other steps: entries since the previous step completed, which covers operator and Manager input since then.</summary>
    private (int, bool, string, List<int>) StepScope(FeatureStatus status)
    {
        if (status <= FeatureStatus.Discovery || status > FeatureStatus.Approval)
        {
            return (-1, true, "the first step; the whole history is listed", []);
        }

        var previous = status - 1;
        var completed = LastIndex(r => r.Type == LogType.Complete && r.Status == previous);
        return completed >= 0
            ? (completed, true, $"entries since {previous} completed", [])
            : (-1, false, $"no entry shows {previous} completing; the whole history is listed", []);
    }

    /// <summary>
    /// For an uncertain boundary: review, operator, Manager and Block entries before it, back to the previous certain
    /// boundary (an earlier implementation report that a completed run wrote) or the start of the history (WI-8 R6.4).
    /// </summary>
    private List<int> Extras(int boundary, List<AgentRun> completed)
    {
        var previous = -1;
        for (var i = boundary - 1; i >= 0; i--)
        {
            if (_finished.Contains(_rows[i].Id) && completed.Any(r => Matches(_rows[i], r)))
            {
                previous = i;
                break;
            }
        }

        return Enumerable.Range(previous + 1, boundary - previous - 1)
            .Where(i => _rows[i].Type != LogType.Start && HandoffReasons.Of(_rows[i]) is not HandoffReasons.Agent)
            .ToList();
    }

    /// <summary>
    /// The latest Approval comment after the boundary from the operator or Manager that is not a DevCraft notice; null when
    /// the Feature came back without one.
    /// </summary>
    private async Task<Guid?> ReturnInstructionAsync(Guid featureId, int boundary, CancellationToken cancellationToken)
    {
        var candidates = _rows.Skip(boundary + 1)
            .Where(r => r.Type == LogType.Comment && r.Status == FeatureStatus.Approval && r.AgentId is null && r.ReviewAgentId is null)
            .Select(r => r.Id).ToList();
        if (candidates.Count == 0)
        {
            return null;
        }

        var notices = (await db.FeatureLogs.AsNoTracking()
            .Where(l => l.FeatureId == featureId && candidates.Contains(l.Id)
                && (l.Content == null || l.Content.StartsWith(FeatureLogMessages.LateReportPrefix) || l.Content == FeatureLogMessages.CanceledMessage))
            .Select(l => l.Id).ToListAsync(cancellationToken)).ToHashSet();
        var instructions = candidates.Where(id => !notices.Contains(id)).ToList();
        return instructions.Count == 0 ? null : instructions[^1];
    }

    /// <summary>The run's own Start entry: same agent and process, at or after the run's start, latest in log order.</summary>
    private int RunStartIndex(AgentRun run) =>
        LastIndex(r => r.Type == LogType.Start && r.AgentId == run.AgentId && r.ReviewAgentId == run.ReviewAgentId
                       && Pid(r.AgentProcessId) == Pid(run.ProcessId?.ToString()) && r.LogDate >= run.StartedAt);

    /// <summary>An entry written by this run: same agent, same process (null and empty are equal), not before the run started.</summary>
    private static bool Matches(HandoffRow row, AgentRun run) =>
        row.AgentId == run.AgentId && Pid(row.AgentProcessId) == Pid(run.ProcessId?.ToString()) && row.LogDate >= run.StartedAt;

    private static string Pid(string? pid) => pid ?? "";

    /// <summary>After the run's own Start entry in log order; without one, logged at or after the run started.</summary>
    private bool AfterStart(int index, int startIndex, AgentRun? run) =>
        startIndex >= 0 ? index > startIndex : run is not null && _rows[index].LogDate >= run.StartedAt;

    private int LastIndex(Func<HandoffRow, bool> predicate)
    {
        for (var i = _rows.Count - 1; i >= 0; i--)
        {
            if (predicate(_rows[i]))
            {
                return i;
            }
        }

        return -1;
    }
}
