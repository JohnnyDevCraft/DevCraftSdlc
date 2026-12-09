using DevCraft.Core.Domain;
using DevCraft.Core.Workflow;
using static DevCraft.Core.Workflow.RequiredLogSelector;

namespace DevCraft.Core.Tests.Workflow;

/// <summary>WI-132 R3.3-R3.11, AC5, AC15: which log entries each assignment must read.</summary>
public class RequiredLogSelectorTests
{
    private static readonly DateTime T0 = new(2026, 5, 1, 9, 0, 0, DateTimeKind.Utc);

    /// <summary>Builds a log and run history in order, one minute apart.</summary>
    private sealed class History
    {
        private DateTime _now = T0;
        public List<LogFacts> Logs { get; } = [];
        public List<RunFacts> Runs { get; } = [];

        public Guid Log(LogType type, FeatureStatus status, int? iteration, string tag = "", DateTime? resolvedAt = null)
        {
            _now = _now.AddMinutes(1);
            var id = Guid.NewGuid();
            Logs.Add(new LogFacts(id, Logs.Count + 1, type, status, iteration, _now, resolvedAt));
            Tags[id] = tag;
            return id;
        }

        public Dictionary<Guid, string> Tags { get; } = [];

        public DateTime Now => _now;

        public void Resolve(Guid id)
        {
            _now = _now.AddMinutes(1);
            var index = Logs.FindIndex(l => l.Id == id);
            Logs[index] = Logs[index] with { ResolvedAt = _now };
        }

        public void Reopen(Guid id)
        {
            var index = Logs.FindIndex(l => l.Id == id);
            Logs[index] = Logs[index] with { ResolvedAt = null };
        }

        public void ImplementationRun(int iteration, AgentRunOutcome outcome, bool reported = true)
        {
            _now = _now.AddMinutes(1);
            Runs.Add(new RunFacts(AgentRunKind.StepAgent, FeatureStatus.Implementation, outcome, reported, _now, iteration));
        }

        /// <summary>One full implementation cycle: work, an agent-reported completion and a review finding.</summary>
        public Guid Cycle(int iteration, string finding)
        {
            Log(LogType.Start, FeatureStatus.Implementation, iteration);
            Log(LogType.Comment, FeatureStatus.Implementation, iteration, $"impl {iteration}", resolvedAt: Now.AddMinutes(1)); // "Implementation finished" notice
            ImplementationRun(iteration, AgentRunOutcome.Completed);
            Log(LogType.Complete, FeatureStatus.Implementation, iteration, $"pr {iteration}");
            return Log(LogType.Comment, FeatureStatus.Approval, iteration, finding);
        }

        public Guid Return(int iteration, string instruction) => Log(LogType.Comment, FeatureStatus.Approval, iteration, instruction);

        public ISet<Guid> Select(FeatureStatus status, int? iteration, Assignment assignment) =>
            RequiredLogSelector.Select(status, iteration, Logs, Runs, assignment).ToHashSet();
    }

    [Fact]
    public void UnresolvedFindingFromThreeCyclesBackStaysRequired()
    {
        var h = new History();
        var finding = h.Cycle(1, "finding 1");
        h.Return(2, "return 2");
        h.Cycle(2, "finding 2");
        h.Return(3, "return 3");
        h.Cycle(3, "finding 3");
        h.Return(4, "return 4");

        Assert.Contains(finding, h.Select(FeatureStatus.Implementation, 4, Assignment.Implementation));
    }

    [Fact]
    public void ResolvedFindingShownToNextReviewThenDropsToHistory()
    {
        var h = new History();
        var finding = h.Cycle(1, "finding 1");
        h.Return(2, "return 2");
        h.Log(LogType.Start, FeatureStatus.Implementation, 2);
        h.Resolve(finding);
        h.ImplementationRun(2, AgentRunOutcome.Completed);
        h.Log(LogType.Complete, FeatureStatus.Implementation, 2, "pr 2");

        Assert.Contains(finding, h.Select(FeatureStatus.Approval, 2, Assignment.Review));

        h.Return(3, "return 3");
        Assert.DoesNotContain(finding, h.Select(FeatureStatus.Implementation, 3, Assignment.Implementation));
    }

    [Fact]
    public void ReopenedFindingRequiredAgain()
    {
        var h = new History();
        var finding = h.Cycle(1, "finding 1");
        h.Return(2, "return 2");
        h.Resolve(finding);
        h.Cycle(2, "finding 2");
        h.Return(3, "return 3");
        Assert.DoesNotContain(finding, h.Select(FeatureStatus.Implementation, 3, Assignment.Implementation));

        h.Reopen(finding);

        Assert.Contains(finding, h.Select(FeatureStatus.Implementation, 3, Assignment.Implementation));
    }

    [Fact]
    public void MultipleReturnCyclesKeepReturnInstructionAndPreviousFindings()
    {
        var h = new History();
        var f1 = h.Cycle(1, "finding 1");
        var r2 = h.Return(2, "return 2");
        var f2 = h.Cycle(2, "finding 2");
        h.Resolve(f1);
        var r3 = h.Return(3, "return 3");

        var selected = h.Select(FeatureStatus.Implementation, 3, Assignment.Implementation);

        Assert.Contains(r3, selected);
        Assert.Contains(f2, selected);
        Assert.Contains(r2, selected); // unresolved operator instruction stays required
        Assert.DoesNotContain(f1, selected); // resolved, created two cycles back
        var implementationResult2 = h.Logs.Single(l => h.Tags[l.Id] == "impl 2").Id;
        Assert.Contains(implementationResult2, selected); // previous cycle's result, resolved notice, still context
    }

    [Fact]
    public void FailedRetryDoesNotAdvanceBoundary()
    {
        var h = new History();
        h.Cycle(1, "finding 1");
        h.Return(2, "return 2");
        var attempt = h.Log(LogType.Comment, FeatureStatus.Implementation, 2, "attempt 2 notes", resolvedAt: T0.AddYears(1));
        h.ImplementationRun(2, AgentRunOutcome.Failed);
        h.ImplementationRun(2, AgentRunOutcome.Completed, reported: false); // ended without an agent report
        h.Log(LogType.Complete, FeatureStatus.Implementation, 2, "manual move");
        h.Return(3, "return 3");

        var selected = h.Select(FeatureStatus.Implementation, 3, Assignment.Implementation);

        var impl1 = h.Logs.Single(l => h.Tags[l.Id] == "impl 1").Id;
        Assert.Contains(impl1, selected); // boundary stays at the last agent-reported completion (iteration 1)
        Assert.Contains(attempt, selected);
    }

    [Fact]
    public void ManualMoveDoesNotAdvanceBoundary()
    {
        var h = new History();
        h.Cycle(1, "finding 1");
        h.Return(2, "return 2");
        h.Log(LogType.Complete, FeatureStatus.Implementation, 2, "Moved from Implementation to Approval by the operator.");
        h.Return(3, "return 3");

        var selected = h.Select(FeatureStatus.Implementation, 3, Assignment.Implementation);

        Assert.Contains(h.Logs.Single(l => h.Tags[l.Id] == "impl 1").Id, selected);
    }

    [Fact]
    public void NotesAfterReviewAndDuringActiveRunIncluded()
    {
        var h = new History();
        h.Cycle(1, "finding 1");
        var note = h.Log(LogType.Comment, FeatureStatus.Approval, 1, "operator note after review");
        h.Return(2, "return 2");
        h.Log(LogType.Start, FeatureStatus.Implementation, 2);
        var during = h.Log(LogType.Comment, FeatureStatus.Implementation, 2, "note during run");

        var selected = h.Select(FeatureStatus.Implementation, 2, Assignment.Implementation);

        Assert.Contains(note, selected);
        Assert.Contains(during, selected);
    }

    [Fact]
    public void LegacyUnknownIterationFallsBackConservatively()
    {
        var h = new History();
        var old = h.Log(LogType.Comment, FeatureStatus.Implementation, null, "old resolved", resolvedAt: T0.AddMinutes(2));
        var unresolved = h.Log(LogType.Comment, FeatureStatus.Approval, null, "old unresolved");
        h.ImplementationRun(0, AgentRunOutcome.Completed);
        h.Runs[^1] = h.Runs[^1] with { Iteration = null };
        var since = h.Log(LogType.Complete, FeatureStatus.Implementation, null, "after completion", resolvedAt: T0.AddYears(1));

        var selected = h.Select(FeatureStatus.Implementation, null, Assignment.Implementation);

        Assert.Contains(unresolved, selected);
        Assert.Contains(since, selected);
        Assert.DoesNotContain(old, selected);
    }

    [Fact]
    public void BlockedAndResumedStepSets()
    {
        var h = new History();
        var earlierBlock = h.Log(LogType.Block, FeatureStatus.Research, null, "earlier block", resolvedAt: T0.AddYears(1));
        var earlierAnswer = h.Log(LogType.Comment, FeatureStatus.Blocked, null, "earlier answer", resolvedAt: T0.AddYears(1));
        h.Log(LogType.Complete, FeatureStatus.Research, null, "research done");
        var unrelated = h.Log(LogType.Start, FeatureStatus.Planning, null, "planning started");
        var block = h.Log(LogType.Block, FeatureStatus.Planning, null, "current block", resolvedAt: T0.AddYears(1));
        var answer = h.Log(LogType.Comment, FeatureStatus.Blocked, null, "answer", resolvedAt: T0.AddYears(1));

        var blocked = h.Select(FeatureStatus.Blocked, null, Assignment.Blocked);
        Assert.Contains(block, blocked);
        Assert.Contains(answer, blocked);
        Assert.Contains(earlierBlock, blocked);
        Assert.Contains(earlierAnswer, blocked);

        var resumed = h.Select(FeatureStatus.Planning, null, Assignment.Step);
        Assert.Contains(block, resumed);
        Assert.Contains(answer, resumed);
        Assert.Contains(unrelated, resumed);
        Assert.DoesNotContain(earlierBlock, resumed); // resolved, from an earlier step
    }

    [Fact]
    public void StepAndReviewRunSets()
    {
        var h = new History();
        var discovery = h.Log(LogType.Comment, FeatureStatus.Discovery, null, "discovery note", resolvedAt: T0.AddYears(1));
        var question = h.Log(LogType.Comment, FeatureStatus.Discovery, null, "open question");
        h.Log(LogType.Complete, FeatureStatus.Discovery, null, "discovery done");
        var clarification = h.Log(LogType.Start, FeatureStatus.Clarification, null, "clarification started");

        var step = h.Select(FeatureStatus.Clarification, null, Assignment.Step);
        Assert.Contains(question, step);
        Assert.Contains(clarification, step);
        Assert.DoesNotContain(discovery, step);

        var r = new History();
        r.Cycle(1, "finding 1");
        var ret = r.Return(2, "return 2");
        r.Log(LogType.Start, FeatureStatus.Implementation, 2);
        var impl = r.Log(LogType.Comment, FeatureStatus.Implementation, 2, "impl 2", resolvedAt: T0.AddYears(1));
        r.ImplementationRun(2, AgentRunOutcome.Completed);
        r.Log(LogType.Complete, FeatureStatus.Implementation, 2, "pr 2");

        var review = r.Select(FeatureStatus.Approval, 2, Assignment.Review);
        Assert.Contains(ret, review);
        Assert.Contains(impl, review);
    }

    [Fact]
    public void CompletedHistoryNotRequired()
    {
        var h = new History();
        var f1 = h.Cycle(1, "finding 1");
        h.Resolve(f1);
        h.Return(2, "return 2");
        h.Cycle(2, "finding 2");
        h.Return(3, "return 3");
        h.Cycle(3, "finding 3");
        h.Return(4, "return 4");

        var selected = h.Select(FeatureStatus.Implementation, 4, Assignment.Implementation);

        Assert.DoesNotContain(h.Logs.Single(l => h.Tags[l.Id] == "impl 1").Id, selected);
        Assert.DoesNotContain(f1, selected);
        Assert.True(selected.Count < h.Logs.Count);
    }
}
