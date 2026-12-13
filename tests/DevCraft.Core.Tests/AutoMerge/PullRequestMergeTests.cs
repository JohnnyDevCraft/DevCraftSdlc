using DevCraft.Core.Automation;
using DevCraft.Core.Domain;
using DevCraft.Core.Workflow;
using DevCraft.Core.Workflow.AutoMerge;

namespace DevCraft.Core.Tests.AutoMerge;

/// <summary>TEST-401 to TEST-411 (WI-145 R23 to R29, R40 to R42, R44, R49): when DevCraft asks GitHub for a merge, and what it makes of the answer.</summary>
public sealed class PullRequestMergeTests : IDisposable
{
    private const string NewHead = "2222222222222222222222222222222222222222";

    private readonly EngineHarness _h = new();
    private readonly FakeGitHub _gh = new();
    private readonly Feature _feature;
    private readonly ReviewAgent _reviewer;

    public PullRequestMergeTests()
    {
        _reviewer = new ReviewAgent { Name = "Security", System = _h.System, Model = _h.Model, Active = true };
        _h.Context.ReviewAgents.Add(_reviewer);
        _feature = Add(7);
    }

    public void Dispose() => _h.Dispose();

    private PullRequestJson Pr => _gh.PullRequests[7];

    private Feature Add(int number)
    {
        var feature = _h.AddFeature(FeatureStatus.Approval, AutomationLevel.None);
        feature.PullRequestUrl = $"https://github.com/o/r/pull/{number}";
        feature.Branch = "feature/x";
        feature.StatusChangedAt = _h.Clock.UtcNow;
        feature.Project.AutoMerge = true;
        _h.Context.SaveChanges();
        return feature;
    }

    private FeatureMergeState StateOf(Feature? feature = null) => _h.Context.FeatureMergeStates.Single(s => s.FeatureId == (feature ?? _feature).Id);

    private FeatureStatus Status(Feature? feature = null) => _h.Context.Features.Single(f => f.Id == (feature ?? _feature).Id).Status;

    private void Approve(Feature? feature = null, string head = PullRequestJson.Head, ReviewVerdict? verdict = ReviewVerdict.Approved)
    {
        _h.Context.AgentRuns.Add(new AgentRun
        {
            Kind = AgentRunKind.Review, FeatureId = (feature ?? _feature).Id, ReviewAgentId = _reviewer.Id, Status = FeatureStatus.Approval,
            StartedAt = _h.Clock.UtcNow, EndedAt = _h.Clock.UtcNow, Reported = true, Outcome = AgentRunOutcome.Completed,
            ReviewedCommit = head, ReviewVerdict = verdict,
        });
        _h.Context.SaveChanges();
    }

    private PullRequestStep Step() => new(new HarnessGate(_h), new PullRequestMonitor(_gh, _h.Directory.Path), new PullRequestMerger(_gh, _h.Directory.Path), _h.Git, _h.Log);

    private async Task RunStep(int minutes = 6)
    {
        _h.Clock.Advance(TimeSpan.FromMinutes(minutes));
        await Step().RunAsync();
    }

    /// <summary>The first read; the next step may merge.</summary>
    private async Task FirstRead()
    {
        Approve();
        await Step().RunAsync();
        Assert.Empty(_gh.Merges);
    }

    [Fact]
    public async Task MergesTheExpectedHeadOnceAndCompletesTheFeature()
    {
        await FirstRead();

        await RunStep();
        await RunStep();

        Assert.Equal($"gh pr merge 'https://github.com/o/r/pull/7' --merge --match-head-commit '{PullRequestJson.Head}'", Assert.Single(_gh.Merges));
        Assert.Equal(FeatureStatus.Complete, Status());
        Assert.Equal((AutoMergeStatus.Merged, "Merged by DevCraft."), (StateOf().Status, StateOf().ReasonText));
        Assert.Equal(PullRequestJson.Head, StateOf().ExpectedHead);
        Assert.NotNull(StateOf().Snapshot);
        Assert.Single(_h.Context.FeatureLogs, l => l.Type == LogType.Complete);
        Assert.Contains(_h.Context.FeatureLogs, l => l.Content!.StartsWith("DevCraft asks GitHub to merge") && l.Content.Contains("Security") && l.Content.Contains("build"));
        Assert.Equal(RepoCleanupStatus.Pending, _h.Context.Repos.Single(r => r.Id == _feature.RepoId).CleanupStatus);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task EitherSwitchOffSendsNothing(bool project, bool service)
    {
        _feature.Project.AutoMerge = project;
        _h.Switch.Enabled = service;
        await FirstRead();

        await RunStep();

        Assert.Empty(_gh.Merges);
        Assert.Equal(FeatureStatus.Approval, Status());
        Assert.Contains("A person must merge it", StateOf().ReasonText);
    }

    [Fact]
    public async Task OnlyTheProjectThatIsOnMerges()
    {
        _gh.PullRequests[8] = new PullRequestJson();
        var other = Add(8);
        other.Project.AutoMerge = false;
        Approve(other);
        await FirstRead();

        await RunStep();

        Assert.Equal((FeatureStatus.Complete, FeatureStatus.Approval), (Status(), Status(other)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(ReviewVerdict.Blocking)]
    public async Task WithoutAnApprovalNothingIsSent(ReviewVerdict? verdict)
    {
        Approve(verdict: verdict);
        await Step().RunAsync();
        await RunStep();
        Assert.Empty(_gh.Merges);
    }

    [Fact]
    public async Task ZeroReviewersNeverMerge()
    {
        _reviewer.Active = false;
        await FirstRead();
        await RunStep();
        Assert.Empty(_gh.Merges);
        Assert.Equal("no-reviewers", StateOf().ReasonCode);
    }

    // The last check (R23): read 1 is the first poll, read 2 the second, read 3 the last check.

    [Theory]
    [InlineData("head")]
    [InlineData("base")]
    [InlineData("base-tip")]
    [InlineData("check")]
    [InlineData("late-check")]
    [InlineData("draft")]
    [InlineData("switch")]
    [InlineData("project-switch")]
    [InlineData("reviewer")]
    [InlineData("lock")]
    [InlineData("open-run")]
    [InlineData("stopping")]
    public async Task AChangeAtTheLastCheckCancelsTheMerge(string change)
    {
        await FirstRead();
        _gh.OnRead = read =>
        {
            if (read != 3) return;
            switch (change)
            {
                case "head": Pr.HeadCommit = NewHead; Pr.BranchTip = NewHead; break;
                case "base": Pr.BehindBy = 1; break;
                case "base-tip": Pr.BaseCommit = NewHead; break; // the branch still contains it, but the base is not the one decided on
                case "check": Pr.Checks = [PullRequestJson.Run("build", "COMPLETED", "FAILURE")]; break;
                case "late-check": Pr.Checks.Add(PullRequestJson.Run("late", "COMPLETED", "SUCCESS")); break;
                case "draft": Pr.Draft = true; break;
                case "switch": _h.Switch.Enabled = false; break;
                case "project-switch": _feature.Project.AutoMerge = false; break;
                case "reviewer": _h.Context.ReviewAgents.Add(new ReviewAgent { Name = "New", System = _h.System, Model = _h.Model, Active = true }); break;
                case "lock": _h.Group.IsLocked = true; break;
                case "open-run": _h.Context.AgentRuns.Add(new AgentRun { Kind = AgentRunKind.StepAgent, FeatureId = _feature.Id, StartedAt = _h.Clock.UtcNow }); break;
                case "stopping": _h.Options.Stopping = true; break;
            }

            _h.Context.SaveChanges();
        };

        await RunStep();

        Assert.Equal(3, _gh.Reads);
        Assert.Empty(_gh.Merges);
        Assert.Equal(FeatureStatus.Approval, Status());
        Assert.Null(StateOf().RequestOutcome);
    }

    [Fact]
    public async Task UnreadableBranchRulesSendNothing()
    {
        await FirstRead();
        _gh.Rules = new ShellResult(1, "", "HTTP 500");

        await RunStep();

        Assert.Empty(_gh.Merges);
        Assert.Contains("rules of the branch main", StateOf().ReasonText);
    }

    [Theory]
    [InlineData(true, true, true, "[]", MergeMethod.Merge)]
    [InlineData(false, true, true, "[]", MergeMethod.Squash)]
    [InlineData(false, false, true, "[]", MergeMethod.Rebase)]
    [InlineData(false, false, false, "[]", null)]
    [InlineData(true, true, true, "[{\"type\":\"required_linear_history\"}]", MergeMethod.Squash)]
    [InlineData(true, true, true, "[{\"type\":\"pull_request\",\"parameters\":{\"allowed_merge_methods\":[\"rebase\",\"squash\"]}},{\"type\":\"pull_request\",\"parameters\":{\"allowed_merge_methods\":[\"rebase\"]}}]", MergeMethod.Rebase)]
    [InlineData(true, true, true, "[shell] hello\n[{\"type\":\"merge_queue\"}]", MergeMethod.Queue)]
    public void TheMethodFollowsTheRepositoryAndItsRules(bool merge, bool squash, bool rebase, string rules, MergeMethod? method)
    {
        var pr = PullRequestMonitor.Parse(new PullRequestJson { MergeAllowed = merge, SquashAllowed = squash, RebaseAllowed = rebase }.ToString())!;

        Assert.Equal(method, PullRequestMerger.ParseRules(rules)!.Choose(pr));
    }

    /// <summary>
    /// Code Review finding 2: classic branch protection is not in the rules endpoint, which lists rulesets only. A queue or
    /// linear history set there comes from the pull request's own fields, so <c>gh pr merge</c> is never sent to a queue
    /// branch (where it would turn on GitHub's deferred merge) and a merge commit is not chosen for a linear branch.
    /// </summary>
    [Theory]
    [InlineData(true, null, MergeMethod.Queue)]
    [InlineData(false, true, MergeMethod.Squash)]
    [InlineData(false, false, MergeMethod.Merge)]
    public void ClassicBranchProtectionIsSeenWithEmptyRules(bool queueEnabled, bool? linearHistory, MergeMethod method)
    {
        var pr = PullRequestMonitor.Parse(new PullRequestJson { QueueEnabled = queueEnabled, LinearHistory = linearHistory }.ToString())!;

        Assert.Equal(method, PullRequestMerger.ParseRules("[]")!.Choose(pr));
    }

    [Fact]
    public async Task AClassicMergeQueueIsJoinedAndNeverSentToGhPrMerge()
    {
        _gh.Rules = new ShellResult(0, "[]", "");
        Pr.QueueEnabled = true;
        _gh.OnMerge = pr => { pr.InQueue = true; return new ShellResult(0, "{\"data\":{\"enqueuePullRequest\":{\"mergeQueueEntry\":{\"id\":\"E\"}}}}", ""); };
        await FirstRead();

        await RunStep();

        var sent = Assert.Single(_gh.Merges);
        Assert.Contains("enqueue-pull-request.graphql", sent);
        Assert.DoesNotContain("gh pr merge", sent);
    }

    [Theory]
    [InlineData("")]
    [InlineData("{}")]
    [InlineData("[{}]")]
    public void RulesThatCannotBeReadAreNotNoRules(string output) => Assert.Null(PullRequestMerger.ParseRules(output));

    // TEST-403

    [Fact]
    public async Task AQueuedMergeIsNotACompletion()
    {
        _gh.Rules = new ShellResult(0, "[{\"type\":\"merge_queue\"}]", "");
        _gh.OnMerge = pr => { pr.InQueue = true; return new ShellResult(0, "{\"data\":{\"enqueuePullRequest\":{\"mergeQueueEntry\":{\"id\":\"E\"}}}}", ""); };
        await FirstRead();

        await RunStep();
        await RunStep();

        Assert.Contains($"-f head='{PullRequestJson.Head}'", Assert.Single(_gh.Merges));
        Assert.Equal((FeatureStatus.Approval, AutoMergeStatus.Queued), (Status(), StateOf().Status));

        _h.Switch.Enabled = false;
        Pr.State = "MERGED";
        await RunStep();
        Assert.Equal((FeatureStatus.Complete, "Merged by DevCraft."), (Status(), StateOf().ReasonText));
    }

    [Fact]
    public async Task LeavingTheQueueWithoutAMergeIsARefusal()
    {
        _gh.Rules = new ShellResult(0, "[{\"type\":\"merge_queue\"}]", "");
        _gh.OnMerge = pr => { pr.InQueue = true; return new ShellResult(0, "{}", ""); };
        await FirstRead();
        await RunStep();

        Pr.InQueue = false;
        await RunStep();
        await RunStep();

        Assert.Single(_gh.Merges);
        Assert.Contains("left GitHub's merge queue", StateOf().ReasonText);
    }

    // TEST-405

    [Fact]
    public async Task ARefusedMergeIsNotRepeatedUntilSomethingChanges()
    {
        _gh.OnMerge = _ => new ShellResult(1, "", "GraphQL: Base branch was modified");
        await FirstRead();
        await RunStep();
        await RunStep();
        await RunStep();

        Assert.Single(_gh.Merges);
        Assert.Equal(MergeRequestOutcome.Refused, StateOf().RequestOutcome);
        Assert.Contains("Base branch was modified", StateOf().ReasonText);
        Assert.True(StateOf().NeedsPerson);

        Pr.Checks.Add(PullRequestJson.Run("again", "COMPLETED", "SUCCESS"));
        await RunStep();
        await RunStep();
        Assert.Equal(2, _gh.Merges.Count());
    }

    [Fact]
    public async Task TheOperatorsRunTriesARefusedMergeAgainButAManagersDoesNot()
    {
        _gh.OnMerge = _ => new ShellResult(1, "", "refused");
        await FirstRead();
        await RunStep();
        var workflow = new FeatureWorkflow(_h.Context, _h.Clock);

        Assert.False(workflow.CanRun(_feature.Id, reviewsOnly: true).Ok);
        Assert.True(workflow.CanRun(_feature.Id).Ok);
        workflow.RequestApprovalRun(_feature, LogAuthor.Operator);

        Assert.False(_feature.RunRequested);
        Assert.Null(StateOf().NextPollAt);
        Assert.False(workflow.CanRun(_feature.Id).Ok);
        await Step().RunAsync();
        Assert.Equal(2, _gh.Merges.Count());
    }

    [Fact]
    public async Task AManagersRunRelaunchesReviewsAndLeavesTheRefusal()
    {
        _gh.OnMerge = _ => new ShellResult(1, "", "refused");
        await FirstRead();
        await RunStep();
        Approve(verdict: ReviewVerdict.Blocking);
        _h.Clock.Advance(TimeSpan.FromMinutes(1));
        Approve(verdict: ReviewVerdict.Blocking);
        var workflow = new FeatureWorkflow(_h.Context, _h.Clock);

        Assert.True(workflow.CanRun(_feature.Id, reviewsOnly: true).Ok);
        workflow.RequestApprovalRun(_feature, LogAuthor.Operator, reviewsOnly: true);

        Assert.True(_feature.RunRequested);
        Assert.Equal(MergeRequestOutcome.Refused, StateOf().RequestOutcome);
    }

    // TEST-406

    [Fact]
    public async Task ATimeoutThatMergedAnywayCompletesOnce()
    {
        _gh.OnMerge = pr => { pr.State = "MERGED"; throw new InvalidOperationException("killed"); };
        await FirstRead();

        await RunStep();

        Assert.Equal(FeatureStatus.Complete, Status());
        Assert.Equal("Merged by DevCraft.", StateOf().ReasonText);
    }

    [Fact]
    public async Task AnUnknownOutcomeIsNeverSentAgainByItself()
    {
        _gh.OnMerge = _ => throw new InvalidOperationException("killed");
        await FirstRead();
        await RunStep();
        await RunStep();
        await RunStep();

        Assert.Single(_gh.Merges);
        Assert.Equal("merge-outcome-unknown", StateOf().ReasonCode);
        Assert.True(new FeatureWorkflow(_h.Context, _h.Clock).CanRun(_feature.Id).Ok);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ARestartAfterTheIntentReadsGitHubFirst(bool merged)
    {
        await FirstRead();
        await _h.Step().RunAsync();
        var state = StateOf();
        (state.ExpectedHead, state.RequestedAt, state.RequestOutcome) = (PullRequestJson.Head, _h.Clock.UtcNow, MergeRequestOutcome.Requested);
        _h.Context.SaveChanges();
        if (merged) Pr.State = "MERGED";

        await _h.Engine().TickAsync(startup: true);
        await RunStep();

        Assert.Empty(_gh.Merges);
        Assert.Equal(merged ? FeatureStatus.Complete : FeatureStatus.Approval, Status());
        Assert.Equal(merged ? "merged" : "merge-outcome-unknown", StateOf().ReasonCode);
    }

    // TEST-407, TEST-408

    [Fact]
    public async Task ConcurrentStepsSendOneRequest()
    {
        await FirstRead();
        _h.Clock.Advance(TimeSpan.FromMinutes(6));
        var step = Step();

        await Task.WhenAll(step.RunAsync(), step.RunAsync(), step.RunAsync());

        Assert.Single(_gh.Merges);
    }

    [Fact]
    public async Task TheSecondPullRequestOnTheSameBaseWaits()
    {
        _gh.PullRequests[8] = new PullRequestJson();
        var second = Add(8);
        Approve(second);
        await FirstRead();

        await RunStep();

        Assert.Contains("/pull/7", Assert.Single(_gh.Merges));
        Assert.Equal((FeatureStatus.Complete, FeatureStatus.Approval), (Status(), Status(second)));
        Assert.Null(StateOf(second).NextPollAt);

        _gh.PullRequests[8].BehindBy = 1;
        await RunStep();
        Assert.Single(_gh.Merges);
        Assert.Equal("branch-behind", StateOf(second).ReasonCode);
    }

    /// <summary>
    /// Code Review finding 3: GitHub merged DevCraft's request at the head it named, but the branch has a newer commit by the
    /// next read. The request is settled, the Feature shows that the newer work is not merged and needs a person, and the
    /// base is free again for the next pull request.
    /// </summary>
    [Fact]
    public async Task AMergeOfAnOlderHeadSettlesTheRequestAndFreesTheBase()
    {
        _gh.PullRequests[8] = new PullRequestJson();
        var second = Add(8);
        Approve(second);
        _gh.OnMerge = pr =>
        {
            (pr.State, pr.MergeCommit, pr.BranchTip) = ("MERGED", new string('9', 40), NewHead);
            return new ShellResult(0, "", "");
        };
        await FirstRead();

        await RunStep();
        await RunStep();
        await RunStep();

        Assert.Equal(FeatureStatus.Approval, Status());
        Assert.Equal(("merged-without-latest", true, null), (StateOf().ReasonCode, StateOf().NeedsPerson, StateOf().RequestOutcome));
        Assert.Contains(_gh.Merges, m => m.Contains("/pull/8"));
    }

    /// <summary>
    /// Code Review finding 4: the branch rules cannot be read for a long time. DevCraft backs off, does not go back to ready
    /// in between, writes a few log entries instead of two per step, and asks for a person; once the rules can be read, it merges.
    /// </summary>
    [Fact]
    public async Task UnreadableRulesBackOffAndAskForAPersonWithoutFillingTheLog()
    {
        await FirstRead();
        _gh.Rules = new ShellResult(1, "", "HTTP 403: Resource not accessible");
        var logsBefore = _h.Context.FeatureLogs.Count(l => l.FeatureId == _feature.Id);

        for (var i = 0; i < 20; i++)
        {
            await RunStep(1);
        }

        Assert.Empty(_gh.Merges);
        Assert.True(_gh.Commands.Count(c => c.Contains("/rules/branches/")) <= 6, "The rules were read on almost every step.");
        Assert.True(_h.Context.FeatureLogs.Count(l => l.FeatureId == _feature.Id) - logsBefore <= 3, "The log fills up.");
        Assert.True(StateOf().NeedsPerson);
        Assert.Contains("rules of the branch main", StateOf().ReasonText);

        _gh.Rules = new ShellResult(0, "[]", "");
        await RunStep(16);
        await RunStep(1);
        Assert.Single(_gh.Merges);
    }

    /// <summary>
    /// Code Review finding 6: GitHub refused the request and the read after it failed. GitHub's reason is still recorded, so
    /// the operator sees it; it does not turn into "outcome unknown" two minutes later.
    /// </summary>
    [Fact]
    public async Task ARefusalIsRecordedWhenTheReadAfterItFails()
    {
        _gh.OnMerge = pr =>
        {
            pr.Errors = new System.Text.Json.Nodes.JsonArray(new System.Text.Json.Nodes.JsonObject { ["message"] = "Something went wrong" });
            return new ShellResult(1, "", "GraphQL: Pull request is not mergeable");
        };
        await FirstRead();

        await RunStep();
        await RunStep(3);

        Assert.Single(_gh.Merges);
        Assert.Equal(MergeRequestOutcome.Refused, StateOf().RequestOutcome);
        Assert.Contains("not mergeable", StateOf().RequestError);
    }

    // TEST-409

    [Fact]
    public async Task ASuccessfulCommandAloneProvesNothing()
    {
        _gh.OnMerge = _ => new ShellResult(0, "Merged!", "");
        await FirstRead();

        await RunStep();
        Assert.Equal((FeatureStatus.Approval, AutoMergeStatus.Merging), (Status(), StateOf().Status));

        await RunStep(1);
        Assert.Equal(AutoMergeStatus.Merging, StateOf().Status);
        await RunStep(3);
        Assert.Equal("merge-outcome-unknown", StateOf().ReasonCode);
        Assert.Single(_gh.Merges);
    }

    [Fact]
    public async Task ADeferredGitHubMergeIsAWarningForAPerson()
    {
        _gh.OnMerge = pr => { pr.AutoMerge = true; return new ShellResult(0, "", ""); };
        await FirstRead();

        await RunStep();
        await RunStep();

        Assert.Single(_gh.Merges);
        Assert.True(StateOf().NeedsPerson);
        Assert.Contains("auto-merge", StateOf().ReasonText);
    }

    [Fact]
    public async Task NoCommandEverBypassesDefersOrDeletes()
    {
        await FirstRead();
        await RunStep();

        Assert.All(_gh.Commands, c =>
        {
            foreach (var forbidden in new[] { "--admin", "--auto", "--delete-branch", "--force", "update-branch" })
            {
                Assert.DoesNotContain(forbidden, c);
            }
        });
    }
}
