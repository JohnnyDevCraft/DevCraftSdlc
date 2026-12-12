using DevCraft.Core.Automation;
using DevCraft.Core.Domain;
using DevCraft.Core.Git;
using DevCraft.Core.Workflow;
using Harness = DevCraft.Core.Tests.EngineHarness;

namespace DevCraft.Core.Tests.LocalGit;

/// <summary>
/// A repository with no remote goes from Implementation to Approval with no push, no pull request and no `gh`
/// (WI-143 R6, R7, TEST-081 to TEST-084), on real Git.
/// </summary>
public sealed class AutomationEngineTests : IDisposable
{
    private readonly GitSandbox _sandbox = new();

    public void Dispose() => _sandbox.Dispose();

    /// <summary>A Feature in Implementation whose copy is a real local-only repository on <paramref name="baseBranch"/>.</summary>
    private (Harness H, Feature Feature, string Copy) LocalOnly(string baseBranch = "main")
    {
        var h = new Harness();
        h.LocalGit = new Core.Git.LocalGit();
        h.Group.Path = _sandbox.Root;
        h.AddAgent(FeatureStatus.Implementation);
        var feature = h.AddFeature(FeatureStatus.Implementation, AutomationLevel.Full);
        var copy = _sandbox.CreateLocalOnly(feature.Repo!.FolderName, baseBranch);
        h.Context.SaveChanges();
        return (h, feature, copy);
    }

    private async Task<AgentRun> ImplementAsync(Harness h, string copy, string branch, bool commit = true)
    {
        await h.Engine().TickAsync();
        var run = h.Context.AgentRuns.Single();
        _sandbox.Must(copy, "checkout", "-b", branch);
        if (commit)
        {
            _sandbox.Commit(copy, "work.txt", "work\n", "Feature work");
        }

        new AgentRunReporter(h.Context, h.Clock).CompleteImplementation(run.Id, "[WI-1] - Core", "Body", branch);
        h.Launcher.ExitAll();
        return run;
    }

    [Theory]
    [InlineData("main")]
    [InlineData("master")]
    public async Task LocalOnlySkipsPrAndMovesToApproval(string baseBranch)
    {
        var (h, feature, copy) = LocalOnly(baseBranch);
        using var _ = h;

        var run = await ImplementAsync(h, copy, "user/feature/wi-1-core");
        await h.Engine().TickAsync();

        var after = h.Context.Features.Single(f => f.Id == feature.Id);
        Assert.Equal(FeatureStatus.Approval, after.Status);
        Assert.Null(after.PullRequestUrl);
        Assert.True(h.Context.AgentRuns.Single(r => r.Id == run.Id).PullRequestDone);
        Assert.Empty(h.Shell.Calls);
        Assert.Contains(h.Context.FeatureLogs, l => l.FeatureId == feature.Id && l.Content!.StartsWith(LocalOnlyText.PrNotRequired, StringComparison.Ordinal));
        Assert.Contains($"Branch from `{baseBranch}`", File.ReadAllText(h.Launcher.Launches.Single().PromptFile));
        Assert.DoesNotContain("push the branch to `origin`", File.ReadAllText(h.Launcher.Launches.Single().PromptFile));
    }

    [Fact]
    public async Task LocalOnlyWithoutDossierStillMovesToApproval()
    {
        var (h, feature, copy) = LocalOnly();
        using var _ = h;
        await ImplementAsync(h, copy, "feature/x");
        h.Context.FeatureDocs.RemoveRange(h.Context.FeatureDocs.Where(d => d.FeatureId == feature.Id && d.Type == FileType.PRDossier));
        h.Context.SaveChanges();

        await h.Engine().TickAsync();

        Assert.Equal(FeatureStatus.Approval, h.Context.Features.Single(f => f.Id == feature.Id).Status);
    }

    [Fact]
    public async Task LocalOnlyBranchWithNoCommitsBlocks()
    {
        var (h, feature, copy) = LocalOnly();
        using var _ = h;
        await ImplementAsync(h, copy, "feature/empty", commit: false);

        await h.Engine().TickAsync();

        Assert.Equal(FeatureStatus.Blocked, h.Context.Features.Single(f => f.Id == feature.Id).Status);
        Assert.Contains(h.Context.FeatureLogs, l => l.Type == LogType.Block && l.Content!.Contains("no commit beyond main"));
    }

    [Fact]
    public async Task RemoteGitErrorStillBlocksWithExistingReason()
    {
        using var h = new Harness();
        h.AddAgent(FeatureStatus.Implementation);
        h.AddFeature(FeatureStatus.Implementation, AutomationLevel.Full);
        await h.Engine().TickAsync();
        new AgentRunReporter(h.Context, h.Clock).CompleteImplementation(h.Context.AgentRuns.Single().Id, "[WI-1] - Core", "Body", "b");
        h.Launcher.ExitAll();
        h.Shell.Enqueue(1, "", "git push failed: rejected");

        await h.Engine().TickAsync();

        Assert.Contains(h.Context.FeatureLogs, l => l.Type == LogType.Block && l.Content!.StartsWith(PullRequestBlocks.CreationFailed, StringComparison.Ordinal));
    }

    [Fact]
    public async Task RemoteReadFailureBlocksWithGitMessageBeforeLaunch()
    {
        using var h = new Harness();
        h.LocalGit = new FakeLocalGit { RemotesAnswer = RemotesResult.Failed("git remote failed: not a git repository") };
        h.AddAgent(FeatureStatus.Implementation);
        var feature = h.AddFeature(FeatureStatus.Implementation, AutomationLevel.Full);

        await h.Engine().TickAsync();

        Assert.Empty(h.Launcher.Launches);
        Assert.Equal(FeatureStatus.Blocked, h.Context.Features.Single(f => f.Id == feature.Id).Status);
        Assert.Contains(h.Context.FeatureLogs, l => l.Type == LogType.Block && l.Content!.Contains("not a git repository"));
    }

    [Fact]
    public async Task AmbiguousBaseBlocksBeforeLaunch()
    {
        var (h, feature, copy) = LocalOnly();
        using var _ = h;
        _sandbox.Must(copy, "branch", "master");

        await h.Engine().TickAsync();

        Assert.Empty(h.Launcher.Launches);
        Assert.Contains(h.Context.FeatureLogs, l => l.FeatureId == feature.Id && l.Type == LogType.Block && l.Content!.Contains("Git.BaseBranch"));
    }

    /// <summary>PR #16 security review 1: a branch name a shell would read as code blocks before Approval, nothing is reviewed.</summary>
    [Fact]
    public async Task UnsafeBranchNameBlocksBeforeApproval()
    {
        var (h, feature, copy) = LocalOnly();
        using var _ = h;
        await h.Engine().TickAsync();
        var run = h.Context.AgentRuns.Single();
        _sandbox.Must(copy, "checkout", "-b", "feat$(touch${IFS}x)");
        _sandbox.Commit(copy, "work.txt", "work\n", "Feature work");
        h.Context.Features.Single(f => f.Id == feature.Id).Branch = "feat$(touch${IFS}x)";
        h.Context.SaveChanges();
        new AgentRunReporter(h.Context, h.Clock).CompleteImplementation(run.Id, "[WI-1] - Core", "Body", null);
        h.Launcher.ExitAll();

        await h.Engine().TickAsync();

        Assert.Equal(FeatureStatus.Blocked, h.Context.Features.Single(f => f.Id == feature.Id).Status);
        Assert.Contains(h.Context.FeatureLogs, l => l.Type == LogType.Block && l.Content!.Contains("letters, digits"));
    }

    /// <summary>TEST-086 (R6.4, R7.1): from launch to Approval a local-only Feature makes no push, no `gh` call and no network Git call.</summary>
    [Fact]
    public async Task LocalOnlyMakesNoNetworkCalls()
    {
        var (h, feature, copy) = LocalOnly();
        using var _ = h;
        await ImplementAsync(h, copy, "feature/quiet");

        await h.Engine().TickAsync();

        Assert.Equal(FeatureStatus.Approval, h.Context.Features.Single(f => f.Id == feature.Id).Status);
        Assert.Empty(h.Shell.Calls);
        Assert.DoesNotContain(h.Git.Commands, c => c.Command.StartsWith("push", StringComparison.Ordinal) || c.Command.StartsWith("fetch", StringComparison.Ordinal));
        Assert.Empty(h.Git.FastForwards);
        Assert.Empty(_sandbox.Must(copy, "remote").Trim());
    }

    /// <summary>A local-only Feature in Approval on <paramref name="branch"/> with one commit beyond main, and one review agent.</summary>
    private (Harness H, Feature Feature, string Copy) LocalApproval(string branch = "feature/r", int reviewers = 1)
    {
        var h = new Harness();
        h.LocalGit = new Core.Git.LocalGit();
        h.Group.Path = _sandbox.Root;
        var feature = h.AddFeature(FeatureStatus.Approval, AutomationLevel.None);
        var copy = _sandbox.CreateLocalOnly(feature.Repo!.FolderName);
        _sandbox.Must(copy, "checkout", "-b", branch);
        _sandbox.Commit(copy, "work.txt", "work\n", "Feature work");
        feature.Branch = branch;
        feature.StatusChangedAt = h.Clock.UtcNow;
        feature.Iteration = 1;
        for (var i = 0; i < reviewers; i++)
        {
            h.Context.ReviewAgents.Add(new ReviewAgent { Name = "Reviewer " + i, System = h.System, Model = h.Model, Active = true });
        }

        h.Context.SaveChanges();
        return (h, feature, copy);
    }

    /// <summary>TEST-087 (R8.1).</summary>
    [Fact]
    public async Task LocalOnlyFeatureInApprovalBecomesReviewCandidate()
    {
        var (h, feature, _) = LocalApproval();
        using var _h = h;

        await h.Engine().TickAsync();

        var run = Assert.Single(h.Context.AgentRuns.Where(r => r.FeatureId == feature.Id));
        Assert.Equal(AgentRunKind.Review, run.Kind);
        var prompt = File.ReadAllText(h.Launcher.Launches.Single().PromptFile);
        Assert.Matches(@"git diff [0-9a-f]{40}\.\.[0-9a-f]{40}", prompt);
        Assert.DoesNotContain("gh pr", prompt);
    }

    /// <summary>TEST-089 (D6, R8.3): the review reads the Feature's own copy, never a review-group copy.</summary>
    [Fact]
    public async Task LocalReviewRunsInOwnCopyNotForPrs()
    {
        var (h, feature, copy) = LocalApproval();
        using var _h = h;
        var prGroup = new RepoGroup { Name = "PR", Path = Path.Combine(h.Directory.Path, "pr"), ForPrs = true, SortOrder = 5 };
        h.Context.Repos.Add(new Repo { ProjectId = feature.ProjectId, RepoGroup = prGroup, FolderName = "pr1" });
        h.Context.SaveChanges();

        await h.Engine().TickAsync();

        Assert.Equal(copy, Assert.Single(h.Launcher.Launches).WorkingDirectory);
    }

    /// <summary>TEST-090 (R8.5, D14).</summary>
    [Fact]
    public async Task ReviewRunRecordsReviewedCommit()
    {
        var (h, feature, copy) = LocalApproval();
        using var _h = h;

        await h.Engine().TickAsync();

        Assert.Equal(_sandbox.Head(copy), h.Context.AgentRuns.Single(r => r.FeatureId == feature.Id).ReviewedCommit);
    }

    /// <summary>A finished review at the tip binds the Feature to that commit, and no second review starts (R8.5).</summary>
    [Fact]
    public async Task FinishedReviewAtTipSetsFeatureReviewedCommit()
    {
        var (h, feature, copy) = LocalApproval();
        using var _h = h;
        await h.Engine().TickAsync();
        var run = h.Context.AgentRuns.Single(r => r.FeatureId == feature.Id);
        new AgentRunReporter(h.Context, h.Clock).Comment(run.Id, "Looks fine.");
        h.Launcher.ExitAll();

        await h.Engine().TickAsync();

        Assert.Equal(_sandbox.Head(copy), h.Context.Features.Single(f => f.Id == feature.Id).ReviewedCommit);
        Assert.Single(h.Context.AgentRuns.Where(r => r.FeatureId == feature.Id));
    }

    /// <summary>
    /// PR #16 review B1: a review run that ended without completing (crashed, timed out) does not bind the tip, so Merge
    /// Locally stays closed; the reviewer is not relaunched on every tick either.
    /// </summary>
    [Fact]
    public async Task FailedReviewAtTipLeavesReviewedCommitNull()
    {
        var (h, feature, _) = LocalApproval();
        using var _h = h;
        await h.Engine().TickAsync();
        h.Launcher.ExitAll(); // ends with no report: Failed

        await h.Engine().TickAsync();
        await h.Engine().TickAsync();

        var run = Assert.Single(h.Context.AgentRuns.Where(r => r.FeatureId == feature.Id));
        Assert.Equal(AgentRunOutcome.Failed, run.Outcome);
        Assert.Null(h.Context.Features.Single(f => f.Id == feature.Id).ReviewedCommit);
    }

    /// <summary>PR #16 review B1: the operator's Run relaunches only the reviewer that did not complete; its completion binds the tip.</summary>
    [Fact]
    public async Task RunAfterIncompleteReviewRelaunchesThatReviewerAndBinds()
    {
        var (h, feature, copy) = LocalApproval(reviewers: 2);
        using var _h = h;
        await h.Engine().TickAsync();
        var first = h.Context.AgentRuns.Single(r => r.FeatureId == feature.Id);
        new AgentRunReporter(h.Context, h.Clock).Review(first.Id, "approved", first.ReviewedCommit, "Looks fine.");
        h.Launcher.ExitAll();
        await h.Engine().TickAsync();
        h.Launcher.ExitAll(); // the second reviewer fails
        await h.Engine().TickAsync();
        Assert.Null(h.Context.Features.Single(f => f.Id == feature.Id).ReviewedCommit);
        Assert.Equal(["Reviewer 1"], IncompleteReviews.Names(h.Context, h.Context.Features.Single(f => f.Id == feature.Id)));

        var workflow = new FeatureWorkflow(h.Context, h.Clock);
        Assert.True(workflow.CanRun(feature.Id).Ok);
        h.Clock.Advance(TimeSpan.FromMinutes(1));
        workflow.RequestReviewRetry(h.Context.Features.Single(f => f.Id == feature.Id), LogAuthor.Operator);
        Assert.Contains(h.Context.FeatureLogs, l => l.FeatureId == feature.Id && l.Content!.StartsWith(IncompleteReviews.RetryPrefix + " Reviewer 1", StringComparison.Ordinal));
        h.Clock.Advance(TimeSpan.FromMinutes(1));
        await h.Engine().TickAsync();

        var runs = h.Context.AgentRuns.Where(r => r.FeatureId == feature.Id).OrderBy(r => r.StartedAt).ToList();
        Assert.Equal(3, runs.Count);
        Assert.Equal(runs[1].ReviewAgentId, runs[2].ReviewAgentId);
        new AgentRunReporter(h.Context, h.Clock).Review(runs[2].Id, "approved", runs[2].ReviewedCommit, "Fine now.");
        h.Launcher.ExitAll();
        await h.Engine().TickAsync();

        Assert.Equal(_sandbox.Head(copy), h.Context.Features.Single(f => f.Id == feature.Id).ReviewedCommit);
        Assert.Empty(IncompleteReviews.Names(h.Context, h.Context.Features.Single(f => f.Id == feature.Id)));
        Assert.False(h.Context.Features.Single(f => f.Id == feature.Id).RunRequested);
        Assert.False(workflow.CanRun(feature.Id).Ok);
    }

    /// <summary>TEST-091 (R8.5): a commit after the review makes it stale; a new review starts and the binding clears.</summary>
    [Fact]
    public async Task MovedTipMakesReviewStaleAndRequeues()
    {
        var (h, feature, copy) = LocalApproval();
        using var _h = h;
        await h.Engine().TickAsync();
        new AgentRunReporter(h.Context, h.Clock).Comment(h.Context.AgentRuns.Single().Id, "Looks fine.");
        h.Launcher.ExitAll();
        await h.Engine().TickAsync();

        _sandbox.Commit(copy, "more.txt", "more\n", "More work");
        await h.Engine().TickAsync();

        var runs = h.Context.AgentRuns.Where(r => r.FeatureId == feature.Id).OrderBy(r => r.StartedAt).ToList();
        Assert.Equal(2, runs.Count);
        Assert.Equal(_sandbox.Head(copy), runs[1].ReviewedCommit);
        Assert.Null(h.Context.Features.Single(f => f.Id == feature.Id).ReviewedCommit);
    }

    /// <summary>With no review agent the tip is the reviewed commit the merge preview shows (TASK-049).</summary>
    [Fact]
    public async Task NoReviewAgentsBindsTheTip()
    {
        var (h, feature, copy) = LocalApproval(reviewers: 0);
        using var _h = h;

        await h.Engine().TickAsync();

        Assert.Equal(_sandbox.Head(copy), h.Context.Features.Single(f => f.Id == feature.Id).ReviewedCommit);
    }

    /// <summary>
    /// TEST-092, changed by WI-145 R12: a PR review runs at the polled head and records it. The local merge binding stays
    /// empty and the local branch tip is never read.
    /// </summary>
    [Fact]
    public async Task PrReviewRunsAtThePolledHead()
    {
        using var h = new Harness();
        var local = new RecordingLocalGit();
        h.LocalGit = local;
        var feature = h.AddFeature(FeatureStatus.Approval, AutomationLevel.None);
        feature.PullRequestUrl = "https://github.com/o/r/pull/1";
        feature.Branch = "b";
        feature.StatusChangedAt = h.Clock.UtcNow;
        h.Context.ReviewAgents.Add(new ReviewAgent { Name = "Security", System = h.System, Model = h.Model, Active = true });
        h.Context.SaveChanges();
        await h.PollAsync(feature);
        await h.Engine().TickAsync();
        new AgentRunReporter(h.Context, h.Clock).Comment(h.Context.AgentRuns.Single().Id, "ok");
        h.Launcher.ExitAll();

        await h.Engine().TickAsync();

        Assert.Single(h.Context.AgentRuns);
        Assert.Equal(AutoMerge.PullRequestJson.Head, h.Context.AgentRuns.Single().ReviewedCommit);
        Assert.Null(h.Context.Features.Single().ReviewedCommit);
        Assert.DoesNotContain("gh pr checkout", File.ReadAllText(h.Launcher.Launches.Single().PromptFile));
        Assert.DoesNotContain(local.Calls, c => c.StartsWith("Tip", StringComparison.Ordinal));
    }

    /// <summary>
    /// TEST-093 (R8.4): findings return the Feature for fixes; the fix is committed on the same branch; back in Approval a
    /// new review runs at the new tip and binds it. (Planned as a Service test; run here on the engine with real Git.)
    /// </summary>
    [Fact]
    public async Task ReturnForFixesThenReReviewThenApprovalReady()
    {
        var (h, feature, copy) = LocalApproval();
        using var _h = h;
        h.AddAgent(FeatureStatus.Implementation);
        await h.Engine().TickAsync();
        new AgentRunReporter(h.Context, h.Clock).Comment(h.Context.AgentRuns.Single().Id, "Missing a test.");
        h.Launcher.ExitAll();
        await h.Engine().TickAsync();
        var first = _sandbox.Head(copy);

        h.Clock.Advance(TimeSpan.FromMinutes(1));
        Assert.True(new FeatureWorkflow(h.Context, h.Clock).ReturnToImplementation(feature.Id, "Add the test.").Ok);
        h.Context.Features.Single(f => f.Id == feature.Id).RunRequested = true;
        h.Context.SaveChanges();
        await h.Engine().TickAsync();
        var fix = h.Context.AgentRuns.Single(r => r.Kind == AgentRunKind.StepAgent);
        _sandbox.Commit(copy, "test.txt", "test\n", "Add the test");
        new AgentRunReporter(h.Context, h.Clock).CompleteImplementation(fix.Id, "[WI-1] - Core", "Body", "feature/r");
        h.Launcher.ExitAll();
        h.Clock.Advance(TimeSpan.FromMinutes(1));
        await h.Engine().TickAsync();
        await h.Engine().TickAsync();

        var after = h.Context.Features.Single(f => f.Id == feature.Id);
        Assert.Equal(FeatureStatus.Approval, after.Status);
        Assert.Equal(2, after.Iteration);
        var second = h.Context.AgentRuns.Where(r => r.Kind == AgentRunKind.Review).OrderBy(r => r.StartedAt).Last();
        Assert.Equal(_sandbox.Head(copy), second.ReviewedCommit);
        Assert.NotEqual(first, second.ReviewedCommit);
        new AgentRunReporter(h.Context, h.Clock).Comment(second.Id, "Fixed.");
        h.Launcher.ExitAll();
        await h.Engine().TickAsync();
        Assert.Equal(_sandbox.Head(copy), h.Context.Features.Single(f => f.Id == feature.Id).ReviewedCommit);
    }
}
