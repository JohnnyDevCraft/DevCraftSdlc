using DevCraft.Core.Automation;
using DevCraft.Core.Domain;
using DevCraft.Core.Workflow;
using DevCraft.Core.Workflow.AutoMerge;

namespace DevCraft.Core.Tests.AutoMerge;

/// <summary>TEST-304, TEST-305, TEST-307 to TEST-312 (WI-145 R12, R13, R19, R27, R28, R32): polling, reviews at the polled head, and merges by a person.</summary>
public sealed class PullRequestStepTests : IDisposable
{
    private const string NewHead = "2222222222222222222222222222222222222222";

    private readonly EngineHarness _h = new();
    private readonly Feature _feature;

    public PullRequestStepTests()
    {
        _feature = _h.AddFeature(FeatureStatus.Approval, AutomationLevel.None);
        _feature.PullRequestUrl = PullRequestJson.Url;
        _feature.Branch = "feature/x";
        _feature.StatusChangedAt = _h.Clock.UtcNow;
        _h.Context.ReviewAgents.Add(new ReviewAgent { Name = "Security", System = _h.System, Model = _h.Model, Active = true });
        _h.Context.SaveChanges();
    }

    public void Dispose() => _h.Dispose();

    private FeatureMergeState State => _h.Context.FeatureMergeStates.Single(s => s.FeatureId == _feature.Id);

    private string Own => WorkingCopyAllocator.PathOf(_feature.Repo!);

    private async Task Poll(Action<PullRequestJson>? change = null, bool advance = true)
    {
        if (advance) _h.Clock.Advance(TimeSpan.FromMinutes(6));
        var json = new PullRequestJson();
        change?.Invoke(json);
        _h.Shell.Enqueue(0, json.ToString());
        await _h.Step().RunAsync();
    }

    private Repo AddReviewCopy(string name, int order = 5)
    {
        var group = new RepoGroup { Name = "PR " + name, Path = Path.Combine(_h.Directory.Path, "pr" + name), ForPrs = true, SortOrder = order };
        var repo = new Repo { ProjectId = _feature.ProjectId, RepoGroup = group, FolderName = name };
        _h.Context.Repos.Add(repo);
        _h.Context.SaveChanges();
        return repo;
    }

    // TEST-304

    [Fact]
    public async Task GhRunsWithoutTheLock()
    {
        var gate = new HarnessGate(_h);
        var shell = new LockProbe(() => gate.Held);
        var preparedUnderLock = true;
        _h.Git.OnPrepare = _ => preparedUnderLock = gate.Held;

        await new PullRequestStep(gate, new PullRequestMonitor(shell, _h.Directory.Path), new PullRequestMerger(_h.Shell, _h.Directory.Path), _h.Git, _h.Log).RunAsync();

        Assert.False(Assert.Single(shell.Held));
        Assert.False(preparedUnderLock);
        Assert.Equal(PullRequestJson.Head, State.HeadCommit);
    }

    [Fact]
    public async Task AReadForAFeatureThatMovedOnIsDropped()
    {
        var gate = new HarnessGate(_h);
        var shell = new LockProbe(() =>
        {
            new FeatureWorkflow(_h.Context, _h.Clock).ReturnToImplementation(_feature.Id, "Not yet.");
            return false;
        });

        var report = await new PullRequestStep(gate, new PullRequestMonitor(shell, _h.Directory.Path), new PullRequestMerger(_h.Shell, _h.Directory.Path), _h.Git, _h.Log).RunAsync();

        Assert.False(report.Changed);
        Assert.Empty(_h.Context.FeatureMergeStates);
    }

    [Fact]
    public async Task OnlyOneStepRunsAtATime()
    {
        var release = new TaskCompletionSource();
        var shell = new SlowShell(release.Task);
        var step = new PullRequestStep(new HarnessGate(_h), new PullRequestMonitor(shell, _h.Directory.Path), new PullRequestMerger(_h.Shell, _h.Directory.Path), _h.Git, _h.Log);

        var first = step.RunAsync();
        Assert.Same(PullRequestStepReport.Nothing, await step.RunAsync());
        release.SetResult();
        await first;

        Assert.Equal(1, shell.Calls);
    }

    // TEST-305

    [Fact]
    public async Task PollsWhenDueWhateverTheSwitches()
    {
        _h.Switch.Enabled = false;
        await Poll();
        Assert.Single(_h.Shell.Calls);
        Assert.NotNull(State.NextPollAt);

        await _h.Step().RunAsync();
        Assert.Single(_h.Shell.Calls);

        await _h.Engine().TickAsync(startup: true);
        Assert.Single(_h.Engine().DuePolls());
    }

    [Fact]
    public async Task FailuresBackOffAndShowWhy()
    {
        _h.Shell.Enqueue(4, "", "gh auth login");
        await _h.Step().RunAsync();

        Assert.Equal(_h.Clock.UtcNow.AddMinutes(15), State.NextPollAt);
        Assert.Contains("gh auth login", State.ReasonText);
        Assert.Contains(_h.Context.FeatureLogs, l => l.Content!.Contains("gh auth login") && l.ResolvedAt != null);

        _h.Clock.Advance(TimeSpan.FromMinutes(16));
        _h.Shell.Enqueue(1, "", "boom");
        await _h.Step().RunAsync();
        Assert.Equal(_h.Clock.UtcNow.AddMinutes(2), State.NextPollAt);

        await Poll();
        Assert.Null(State.PollError);
        Assert.Equal(0, State.FailureCount);
    }

    // TEST-306, TEST-307 (R19)

    [Fact]
    public async Task ANewHeadStartsClean()
    {
        await Poll();
        var seen = State.HeadSeenAt;
        await Poll();
        Assert.Equal(seen, State.HeadSeenAt);
        Assert.NotNull(State.PreviousChecks);
        State.RequestOutcome = MergeRequestOutcome.Refused;
        State.ExpectedHead = PullRequestJson.Head;
        _h.Context.SaveChanges();

        await Poll(j => { j.HeadCommit = NewHead; j.BranchTip = NewHead; });

        Assert.Equal(NewHead, State.HeadCommit);
        Assert.Equal(_h.Clock.UtcNow, State.HeadSeenAt);
        Assert.Null(State.PreviousChecks);
        Assert.Null(State.RequestOutcome);
        Assert.Null(State.ExpectedHead);
    }

    [Fact]
    public async Task EvidenceNeedsAMinuteAndTheSameChecksTwice()
    {
        MergeEvidence Evidence() => PullRequestEvidence.Of(_feature, State, null, _h.Clock.UtcNow)!;

        await Poll();
        Assert.Equal("checks-settling", Assert.Single(Evidence().Reasons).Code);
        _h.Clock.Advance(TimeSpan.FromMinutes(2));
        Assert.False(Evidence().Satisfied);

        await Poll();
        Assert.True(Evidence().Satisfied);

        await Poll(j => j.Checks.Add(PullRequestJson.Run("late", "COMPLETED", "SUCCESS")));
        Assert.False(Evidence().Satisfied);
        await Poll(j => j.Checks.Add(PullRequestJson.Run("late", "COMPLETED", "SUCCESS")));
        Assert.True(Evidence().Satisfied);
    }

    // TEST-308

    [Fact]
    public async Task AReviewStartsInAPreparedCopyAtThePolledHead()
    {
        var copy = WorkingCopyAllocator.PathOf(AddReviewCopy("a"));
        await _h.Engine().TickAsync();
        Assert.Empty(_h.Launcher.Launches);

        await Poll();
        await _h.Engine().TickAsync();

        Assert.Equal((copy, "feature/x", PullRequestJson.Head), Assert.Single(_h.Git.Prepared));
        Assert.Equal(copy, Assert.Single(_h.Launcher.Launches).WorkingDirectory);
        var run = _h.Context.AgentRuns.Single();
        Assert.Equal(PullRequestJson.Head, run.ReviewedCommit);
        var prompt = File.ReadAllText(_h.Launcher.Launches[0].PromptFile);
        Assert.Contains($"POST /api/runs/{run.Id}/review", prompt);
        Assert.Contains($"git diff {PullRequestJson.Base}...{PullRequestJson.Head}", prompt);
        Assert.DoesNotContain("gh pr checkout", prompt);
    }

    [Fact]
    public async Task ACopyThatCannotBePreparedIsPassedOver()
    {
        var bad = WorkingCopyAllocator.PathOf(AddReviewCopy("a", 1));
        _h.Git.FailPrepare.Add(bad);

        await Poll();
        Assert.DoesNotContain("No working copy", State.ReasonText);
        await _h.Engine().TickAsync();

        Assert.Equal([bad, Own], _h.Git.Prepared.Select(p => p.Path));
        Assert.Equal(Own, Assert.Single(_h.Launcher.Launches).WorkingDirectory);
    }

    [Fact]
    public async Task TheReasonIsShownOnlyWhenNoCopyWorks()
    {
        _h.Git.FailPrepare.Add(Own);

        await Poll();
        await _h.Engine().TickAsync();

        Assert.Empty(_h.Launcher.Launches);
        Assert.Contains("No working copy could be put on the commit", State.ReasonText);

        _h.Git.FailPrepare.Clear();
        await Poll();
        await _h.Engine().TickAsync();
        Assert.Single(_h.Launcher.Launches);
        Assert.DoesNotContain("No working copy", State.ReasonText);
    }

    [Fact]
    public async Task APreparedCopyIsReservedAndCheckedAgainBeforeTheLaunch()
    {
        var copy = AddReviewCopy("a");
        await Poll();
        var holder = Assert.Single(new RepoAvailability(_h.Context, _h.Git, "", _h.Clock, _h.Folders).Holders(null), h => h.RepoId == copy.Id);
        Assert.Equal((CopyHolderKind.Review, _feature.Id), (holder.Kind, holder.FeatureId));
        Assert.False(_h.Folders.TryReserve(Guid.NewGuid(), copy.Id, "x", "y"));

        _h.Git.Heads[WorkingCopyAllocator.PathOf(copy)] = NewHead;
        await _h.Engine().TickAsync();

        Assert.Empty(_h.Launcher.Launches);
        Assert.Empty(_h.Folders.All());
    }

    // TEST-309

    [Fact]
    public async Task ANewHeadIsReviewedAgain()
    {
        await Poll();
        await _h.Engine().TickAsync();
        var run = _h.Context.AgentRuns.Single();
        new AgentRunReporter(_h.Context, _h.Clock).Review(run.Id, "approved", run.ReviewedCommit, "Fine.");
        _h.Launcher.ExitAll();
        await _h.Engine().TickAsync();
        Assert.Single(_h.Context.AgentRuns);
        Assert.Empty(_h.Folders.All());

        await Poll(j => { j.HeadCommit = NewHead; j.BranchTip = NewHead; });
        await _h.Engine().TickAsync();

        Assert.Equal([PullRequestJson.Head, NewHead], _h.Context.AgentRuns.OrderBy(r => r.StartedAt).Select(r => r.ReviewedCommit));
    }

    // TEST-310 to TEST-312

    [Theory]
    [InlineData(PullRequestJson.Head)]
    [InlineData(null)]
    public async Task AMergeByAPersonCompletesTheFeatureWithTheSwitchesOff(string? tip)
    {
        _h.Switch.Enabled = false;

        await Poll(j => { j.State = "MERGED"; j.BranchTip = tip; j.MergeCommit = NewHead; });

        Assert.Equal(FeatureStatus.Complete, _h.Context.Features.Single(f => f.Id == _feature.Id).Status);
        Assert.Equal((AutoMergeStatus.Merged, "Merged outside DevCraft's automatic merge."), (State.Status, State.ReasonText));
        Assert.Contains(_h.Context.FeatureLogs, l => l.Type == LogType.Complete && l.Content!.Contains("not by DevCraft"));
    }

    [Fact]
    public async Task AMergeWithoutTheLatestCommitsStaysInApproval()
    {
        await Poll(j => { j.State = "MERGED"; j.BranchTip = NewHead; });

        Assert.Equal(FeatureStatus.Approval, _feature.Status);
        Assert.Contains("merged without the latest commits", State.ReasonText);
    }

    /// <summary>
    /// Code Review finding 5 (TASK-308): a person merges while a review runs. The Feature completes, and the review run is
    /// stopped and the run request cleared, as an operator's completion does, so it no longer holds an agent slot.
    /// </summary>
    [Fact]
    public async Task AMergeByAPersonStopsTheOpenRunsBeforeItCompletes()
    {
        var review = new AgentRun
        {
            Kind = AgentRunKind.Review, FeatureId = _feature.Id, Status = FeatureStatus.Approval, StartedAt = _h.Clock.UtcNow,
            ReviewedCommit = PullRequestJson.Head,
        };
        _h.Context.AgentRuns.Add(review);
        _feature.RunRequested = true;
        _h.Context.SaveChanges();

        await Poll(j => { j.State = "MERGED"; j.MergeCommit = NewHead; });

        _h.Context.ChangeTracker.Clear();
        var run = _h.Context.AgentRuns.Single(r => r.Id == review.Id);
        Assert.Equal(FeatureStatus.Complete, _h.Context.Features.Single(f => f.Id == _feature.Id).Status);
        Assert.True(run.StopRequestedAt is not null || run.EndedAt is not null, "The review run was neither stopped nor closed.");
        Assert.False(_h.Context.Features.Single(f => f.Id == _feature.Id).RunRequested);
    }

    [Fact]
    public async Task AClosedPullRequestStaysWithItsReason()
    {
        await Poll(j => j.State = "CLOSED");
        await _h.Engine().TickAsync();

        Assert.Equal(FeatureStatus.Approval, _feature.Status);
        Assert.Contains("closed without a merge", State.ReasonText);
        Assert.Empty(_h.Launcher.Launches);
    }

    [Theory]
    [InlineData(null, "has no pull request")]
    [InlineData("https://gitlab.com/o/r/-/merge_requests/3", "not on GitHub")]
    public async Task ARemoteWithoutAGitHubPullRequestNeedsAPerson(string? url, string text)
    {
        _feature.PullRequestUrl = url;
        _h.Context.SaveChanges();

        await _h.Step().RunAsync();
        await _h.Engine().TickAsync();

        Assert.Empty(_h.Shell.Calls);
        Assert.Contains(text, State.ReasonText);
        Assert.Equal(AutoMergeStatus.HumanMergeRequired, State.Status);
    }

    private sealed class LockProbe(Func<bool> held) : IShellRunner
    {
        public List<bool> Held { get; } = [];

        public Task<ShellResult> RunAsync(string commandLine, string workingDirectory, CancellationToken cancellationToken = default)
        {
            Held.Add(held());
            return Task.FromResult(new ShellResult(0, new PullRequestJson().ToString(), ""));
        }

        public string Quote(string value) => value;
    }

    private sealed class SlowShell(Task until) : IShellRunner
    {
        public int Calls { get; private set; }

        public async Task<ShellResult> RunAsync(string commandLine, string workingDirectory, CancellationToken cancellationToken = default)
        {
            Calls++;
            await until;
            return new ShellResult(0, new PullRequestJson().ToString(), "");
        }

        public string Quote(string value) => value;
    }
}
