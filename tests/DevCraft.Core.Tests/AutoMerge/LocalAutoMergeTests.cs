using DevCraft.Core.Automation;
using DevCraft.Core.Domain;
using DevCraft.Core.Git;
using DevCraft.Core.Tests.LocalGit;
using DevCraft.Core.Workflow;
using DevCraft.Core.Workflow.AutoMerge;

namespace DevCraft.Core.Tests.AutoMerge;

/// <summary>
/// TEST-504, TEST-505 and TEST-509 to TEST-514 (WI-145 R30 to R40, R49): a local-only Feature from its last approval to the merge, on real Git.
/// </summary>
public sealed class LocalAutoMergeTests : IDisposable
{
    private readonly GitSandbox _sandbox = new();
    private readonly EngineHarness _h = new(maxAgents: 1);
    private readonly TweakedLocalGit _git = new();
    private readonly ScriptedCommands _shell = new();
    private readonly ValidationCommandRunner _commands;
    private Feature _feature = null!;
    private string _copy = "";
    private string _base = "main";

    public LocalAutoMergeTests()
    {
        _h.LocalGit = _git;
        _h.Group.Path = _sandbox.Root;
        _h.Validations = _commands = new ValidationCommandRunner(_shell, _h.Directory.CreateContext, _h.Options, _h.Clock);
        _h.Context.ReviewAgents.Add(new ReviewAgent { Name = "Security", System = _h.System, Model = _h.Model, Active = true });
        _h.Context.Agents.Add(new Agent { Name = "Builder", System = _h.System, Model = _h.Model, Role = AgentRole.BuildTest, Status = FeatureStatus.Approval });
        _h.Context.SaveChanges();
    }

    public void Dispose()
    {
        _h.Dispose();
        _sandbox.Dispose();
    }

    private void Create(string baseBranch = "main", bool projectSwitch = true)
    {
        _base = baseBranch;
        if (baseBranch is not ("main" or "master"))
        {
            _h.Options.BaseBranch = baseBranch;
        }

        _feature = _h.AddFeature(FeatureStatus.Approval, AutomationLevel.None);
        _copy = _sandbox.CreateLocalOnly(_feature.Repo!.FolderName, baseBranch);
        _sandbox.Must(_copy, "checkout", "-b", "feature/x");
        _sandbox.Commit(_copy, "work.txt", "work\n", "Feature work");
        _feature.Branch = "feature/x";
        _feature.StatusChangedAt = _h.Clock.UtcNow;
        _feature.Project.AutoMerge = projectSwitch;
        _h.Context.SaveChanges();
    }

    private async Task Tick(bool startup = false)
    {
        _h.Clock.Advance(TimeSpan.FromSeconds(30));
        await _h.Engine().TickAsync(startup);
    }

    private List<AgentRun> Runs(AgentRunKind kind) => _h.Context.AgentRuns.Where(r => r.Kind == kind).OrderBy(r => r.StartedAt).ToList();

    private AgentRun Validation => Runs(AgentRunKind.BuildTest)[^1];

    private FeatureStatus Status => _h.Context.Features.Single(f => f.Id == _feature.Id).Status;

    private string? Reason => _h.Context.FeatureMergeStates.Single(s => s.FeatureId == _feature.Id).ReasonCode;

    private string BaseTip => _sandbox.Must(_copy, "rev-parse", _base).Trim();

    private async Task Review(string verdict = "approved", int reviewers = 1)
    {
        for (var i = 0; i < reviewers; i++)
        {
            await Tick();
            var run = _h.Context.AgentRuns.Single(r => r.EndedAt == null);
            Assert.Equal(AgentRunKind.Review, run.Kind);
            Assert.True(new AgentRunReporter(_h.Context, _h.Clock).Review(run.Id, verdict, run.ReviewedCommit, "Looked at it.").Ok);
            _h.Launcher.ExitAll();
        }

        await Tick();
    }

    private async Task Submit(ValidationCommandKind kind, string command = "make")
    {
        var started = _commands.Start(Validation.Id, kind, command);
        Assert.Null(started.Error);
        await _commands.WaitAsync(Validation.Id, started.Id!.Value, TimeSpan.FromSeconds(30), CancellationToken.None);
    }

    private async Task Validate(string outcome = "finished", bool tick = true)
    {
        await Submit(ValidationCommandKind.Build);
        await Submit(ValidationCommandKind.Test);
        Assert.True(new AgentRunReporter(_h.Context, _h.Clock).CompleteValidation(Validation.Id, outcome, "All good.", 12, 0).Ok);
        _h.Launcher.ExitAll();
        if (tick)
        {
            await Tick();
        }
    }

    private void AdvanceBase(string file = "other.txt")
    {
        _sandbox.Must(_copy, "checkout", _base);
        _sandbox.Commit(_copy, file, "other\n", "Base work");
        _sandbox.Must(_copy, "checkout", "feature/x");
    }

    // The whole path

    [Theory]
    [InlineData("main")]
    [InlineData("master")]
    [InlineData("trunk")]
    public async Task AnApprovedAndTestedFeatureIsMergedByDevCraftOnce(string baseBranch)
    {
        Create(baseBranch);
        var tip = _sandbox.Head(_copy);
        await Review();
        Assert.Equal(_copy, _h.Launcher.Launches[^1].WorkingDirectory);

        await Validate();
        await Tick();

        Assert.Equal(FeatureStatus.Complete, Status);
        Assert.Single(Runs(AgentRunKind.BuildTest));
        Assert.Equal(tip, _sandbox.Must(_copy, "rev-parse", baseBranch + "^2").Trim());
        Assert.Equal(ValidationPayload.Of(Validation)!.Tree, _sandbox.Must(_copy, "rev-parse", baseBranch + "^{tree}").Trim());
        var logs = _h.Context.FeatureLogs.Where(l => l.FeatureId == _feature.Id).ToList();
        Assert.Equal("DevCraft", logs.Single(l => l.Content?.StartsWith("Merged feature/x") == true).Origin);
        Assert.Single(logs, l => l.Type == LogType.Complete);
        Assert.Equal("Merged by DevCraft.", _h.Context.FeatureMergeStates.Single().ReasonText);
        // R31: no gh, no push, no remote.
        Assert.Empty(_h.Shell.Calls);
        Assert.Empty(_sandbox.Must(_copy, "remote").Trim());
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task WithASwitchOffItIsTestedAndStaysInApproval(bool project, bool service)
    {
        Create(projectSwitch: project);
        _h.Switch.Enabled = service;
        var before = BaseTip;
        await Review();
        await Validate();
        await Tick();

        Assert.Equal((FeatureStatus.Approval, before), (Status, BaseTip));
        Assert.True(ValidationPayload.Of(Validation)!.Passed);
        Assert.True(new LocalMerge(_h.Context, _git, _h.Clock, null).Merge(_feature.Id, true, _sandbox.Must(_copy, "rev-parse", "feature/x").Trim()).Kind == LocalMergeOutcomeKind.Merged);
        Assert.Contains("outside", _h.Context.FeatureMergeStates.Single().ReasonText);
    }

    // TEST-505

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task TheRunStartsOnceAndOnlyAfterTheLastApproval(int reviewers)
    {
        for (var i = 1; i < reviewers; i++)
        {
            _h.Context.ReviewAgents.Add(new ReviewAgent { Name = "Reviewer " + i, System = _h.System, Model = _h.Model, Active = true });
        }

        Create();
        await Tick();
        Assert.Empty(Runs(AgentRunKind.BuildTest));
        await Review(reviewers: reviewers);
        await Tick();
        await Tick();

        Assert.Single(Runs(AgentRunKind.BuildTest));
        Assert.Equal(reviewers, Runs(AgentRunKind.Review).Count);
    }

    [Fact]
    public async Task ABlockingReviewStartsNoRun()
    {
        Create();
        await Review("blocking");
        await Tick();

        Assert.Empty(Runs(AgentRunKind.BuildTest));
        Assert.Equal("review-blocking", Reason);
    }

    [Fact]
    public async Task ZeroReviewersStartNoRunAndNeverMerge()
    {
        _h.Context.ReviewAgents.RemoveRange(_h.Context.ReviewAgents);
        Create();
        await Tick();
        await Tick();
        Assert.Empty(_h.Context.AgentRuns);
        Assert.Equal("no-reviewers", Reason);
    }

    [Fact]
    public async Task WithoutAnAgentItWaitsWithThatReason()
    {
        _h.Context.Agents.RemoveRange(_h.Context.Agents);
        Create();
        await Review();

        Assert.Empty(Runs(AgentRunKind.BuildTest));
        Assert.Equal("validation-no-agent", Reason);

        _h.Options.BuiltInAgents = new BuiltInAgentChoice("claude", "opus", null);
        await Tick();
        Assert.Null(Validation.AgentId);
    }

    // TEST-504

    [Fact]
    public async Task AnAdvancedBaseIsTestedMergedInATemporaryFolder()
    {
        Create();
        AdvanceBase();
        var (baseTip, tip) = (BaseTip, _sandbox.Head(_copy));
        await Review();

        var payload = ValidationPayload.Of(Validation)!;
        Assert.True(payload.Temporary);
        Assert.Equal(_copy, _h.Launcher.Launches[^1].WorkingDirectory);
        Assert.True(File.Exists(Path.Combine(payload.Folder, "work.txt")) && File.Exists(Path.Combine(payload.Folder, "other.txt")));
        Assert.Equal((baseTip, tip), (BaseTip, _sandbox.Head(_copy)));
        Assert.Equal(payload.Tree, _git.TreeOf(payload.Folder, "HEAD"));
        if (!OperatingSystem.IsWindows())
        {
            // Security Review finding 3: the merged files and what builds leave in them are the operator's only.
            Assert.Equal(PrivateFolderTests.OwnerOnly, File.GetUnixFileMode(_h.Options.ValidationFolder));
        }

        File.WriteAllText(Path.Combine(payload.Folder, "untracked.log"), "left by the build");

        await Validate();

        Assert.All(_shell.Ran, r => Assert.Equal(payload.Folder, r.Folder));
        Assert.False(Directory.Exists(payload.Folder));
        Assert.Equal(FeatureStatus.Complete, Status);
        Assert.Equal(payload.Tree, _sandbox.Must(_copy, "rev-parse", "main^{tree}").Trim());
        Assert.Single(_git.Worktrees(_copy));
    }

    [Fact]
    public async Task AFolderLeftByAStoppedServiceIsRemovedAtStartup()
    {
        Create();
        AdvanceBase();
        await Review();
        var folder = ValidationPayload.Of(Validation)!.Folder;
        var foreign = Path.Combine(_h.Options.ValidationFolder, "not-ours");
        Directory.CreateDirectory(foreign);

        await Tick(startup: true);
        await Tick();

        Assert.False(Directory.Exists(folder));
        Assert.True(Directory.Exists(foreign));
        // TEST-510: the restart does not start another run by itself.
        Assert.Single(Runs(AgentRunKind.BuildTest));
        Assert.Contains("service stopped", ValidationPayload.Of(Validation)!.Reason);
    }

    [Fact]
    public async Task AConflictFailsBeforeAnAgentStarts()
    {
        Create();
        AdvanceBase("work.txt");
        await Review();

        Assert.Empty(Runs(AgentRunKind.BuildTest));
        Assert.Equal("validation-conflict", Reason);
        Assert.Equal(FeatureStatus.Approval, Status);
    }

    // TEST-508 to TEST-510

    [Theory]
    [InlineData("exit", "exit code 2")]
    [InlineData("tracked", "tracked files")]
    [InlineData("blocked", "could not find or run")]
    public async Task AFailureIsShownAndNotRepeatedUntilRun(string how, string reason)
    {
        Create();
        _shell.Answer = (command, folder, _) =>
        {
            if (how == "tracked")
            {
                File.AppendAllText(Path.Combine(folder, "work.txt"), "changed");
            }

            return Task.FromResult(new ShellResult(how == "exit" ? 2 : 0, "", ""));
        };
        await Review();
        await Validate(how == "blocked" ? "blocked" : "finished");
        await Tick();
        await Tick();

        Assert.Equal((FeatureStatus.Approval, "validation-failed"), (Status, Reason));
        Assert.Single(Runs(AgentRunKind.BuildTest));
        var entry = Assert.Single(_h.Context.FeatureLogs, l => l.Content!.StartsWith("Build & Test failed"));
        Assert.Contains(reason, entry.Content);
        Assert.Null(entry.ResolvedAt);

        // Run starts it again; a Manager directive does not (R40, R49).
        var workflow = new FeatureWorkflow(_h.Context, _h.Clock);
        Assert.False(workflow.CanRun(_feature.Id, reviewsOnly: true).Ok);
        Assert.True(workflow.CanRun(_feature.Id).Ok);
        workflow.RequestApprovalRun(_feature, LogAuthor.Operator);
        _sandbox.Must(_copy, "checkout", "--", ".");
        _shell.Answer = (_, _, _) => Task.FromResult(new ShellResult(0, "", ""));
        await Tick();
        Assert.Equal(2, Runs(AgentRunKind.BuildTest).Count);
        await Validate();
        Assert.Equal(FeatureStatus.Complete, Status);
    }

    [Fact]
    public async Task BlockOnThisRunFailsTheValidationAndNeverBlocksTheFeature()
    {
        Create();
        await Review();
        var reporter = new AgentRunReporter(_h.Context, _h.Clock);

        Assert.Contains("validation/complete", reporter.Complete(Validation.Id, "x").Error);
        Assert.Contains("validation/complete", reporter.Comment(Validation.Id, "x").Error);
        Assert.False(reporter.CompleteValidation(Validation.Id, "great", "x", null, null).Ok);
        Assert.True(reporter.Block(Validation.Id, "No compiler.").Ok);
        _h.Launcher.ExitAll();
        await Tick();

        Assert.Equal((FeatureStatus.Approval, "validation-failed"), (Status, Reason));
    }

    [Fact]
    public async Task ATimeoutCancelsTheCommandAndFails()
    {
        Create();
        _shell.Answer = async (_, _, token) => { await Task.Delay(Timeout.Infinite, token); return new ShellResult(0, "", ""); };
        await Review();
        var started = _commands.Start(Validation.Id, ValidationCommandKind.Build, "make");
        _h.Clock.Advance(TimeSpan.FromMinutes(90));
        await Tick();
        await _commands.WaitAsync(Validation.Id, started.Id!.Value, TimeSpan.FromSeconds(30), CancellationToken.None);
        _h.Launcher.ExitAll();
        await Tick();
        await Tick();

        Assert.Contains("time limit", ValidationPayload.Of(Validation)!.Reason);
        Assert.Equal(ValidationCommandResult.TimedOut, _h.Directory.CreateContext().ValidationCommands.Single().Result);
        Assert.Equal(FeatureStatus.Approval, Status);
    }

    // TEST-512

    [Fact]
    public async Task ANewHeadNeedsNewReviewsAndANewValidation()
    {
        Create();
        await Review();
        _sandbox.Commit(_copy, "more.txt", "more\n", "More");
        await Validate();
        Assert.Contains("no longer stands", ValidationPayload.Of(Validation)!.Reason);
        Assert.Equal(FeatureStatus.Approval, Status);

        var review = _h.Context.AgentRuns.Single(r => r.EndedAt == null);
        Assert.Equal((AgentRunKind.Review, _sandbox.Head(_copy)), (review.Kind, review.ReviewedCommit));
    }

    [Fact]
    public async Task ANewBaseNeedsANewValidationOnly()
    {
        Create();
        _h.Switch.Enabled = false;
        await Review();
        await Validate();
        AdvanceBase();
        _h.Switch.Enabled = true;
        await Tick();

        Assert.Equal((FeatureStatus.Approval, 2, 1), (Status, Runs(AgentRunKind.BuildTest).Count, Runs(AgentRunKind.Review).Count));
        await Validate();
        Assert.Equal(FeatureStatus.Complete, Status);
    }

    [Fact]
    public async Task ADirtyCopyIsRefusedOnceAndStaysAssigned()
    {
        Create();
        _h.Switch.Enabled = false;
        await Review();
        await Validate();
        File.WriteAllText(Path.Combine(_copy, "notes.txt"), "mine");
        var before = BaseTip;
        _h.Switch.Enabled = true;
        await Tick();
        await Tick();

        Assert.Equal((FeatureStatus.Approval, "merge-refused", before), (Status, Reason, BaseTip));
        Assert.Single(_h.Context.FeatureLogs, l => l.Content!.Contains("uncommitted changes"));
        Assert.NotNull(_feature.RepoId);
        Assert.Equal("mine", File.ReadAllText(Path.Combine(_copy, "notes.txt")));

        File.Delete(Path.Combine(_copy, "notes.txt"));
        new FeatureWorkflow(_h.Context, _h.Clock).RequestApprovalRun(_feature, LogAuthor.Operator);
        await Tick();
        Assert.Equal(FeatureStatus.Complete, Status);
        Assert.Single(Runs(AgentRunKind.BuildTest));
    }

    [Theory]
    [InlineData("lock")]
    [InlineData("holder")]
    public async Task AHoldKeepsItUnmerged(string hold)
    {
        Create();
        await Review();
        if (hold == "lock")
        {
            _h.Group.IsLocked = true;
        }
        else
        {
            var other = Seed.Feature(_h.Context, FeatureStatus.Discovery, AutomationLevel.None).Item3;
            other.Repo = _feature.Repo;
        }

        _h.Context.SaveChanges();
        var before = BaseTip;
        await Validate();
        await Tick();

        Assert.Equal((FeatureStatus.Approval, before), (Status, BaseTip));
        Assert.StartsWith("hold-", Reason);
    }

    // TEST-514

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task OnlyDevCraftsOwnInterruptedMergeIsRecorded(bool byDevCraft, bool switchOn)
    {
        Create();
        _h.Switch.Enabled = false;
        await Review();
        await Validate();
        var tip = _sandbox.Must(_copy, "rev-parse", "feature/x").Trim();
        new LocalMerge(_h.Context, _git, _h.Clock, null, byDevCraft ? LogAuthor.DevCraft : null)
            .RecordStart(_feature.Id, new LocalMergeTarget(_copy, "feature/x", "main", tip, tip));
        _sandbox.Must(_copy, "checkout", "main");
        _sandbox.Must(_copy, "merge", "--no-ff", "-m", "Merge branch 'feature/x'", tip);
        _h.Switch.Enabled = switchOn;

        await Tick();
        await Tick();

        Assert.Equal(byDevCraft ? FeatureStatus.Complete : FeatureStatus.Approval, Status);
        Assert.Equal(byDevCraft ? 1 : 0, _h.Context.FeatureLogs.Count(l => l.Type == LogType.Complete));
        if (!byDevCraft)
        {
            Assert.Equal("already-on-base", Reason);
        }
    }

    [Fact]
    public async Task AMergeWithAnotherResultThanTheTestedOneIsRefused()
    {
        Create();
        _h.Switch.Enabled = false;
        await Review();
        await Validate();
        var before = BaseTip;

        var outcome = new LocalMerge(_h.Context, _git, _h.Clock, null, LogAuthor.DevCraft)
            .Merge(_feature.Id, true, _sandbox.Must(_copy, "rev-parse", "feature/x").Trim(), expectedTree: new string('1', 40));

        Assert.Equal(LocalMergeOutcomeKind.Refused, outcome.Kind);
        Assert.Contains("built and tested", outcome.Message);
        Assert.Equal((FeatureStatus.Approval, before), (Status, BaseTip));
    }

    private void Hook(string name, string script)
    {
        var hook = Path.Combine(_copy, ".git", "hooks", name);
        Directory.CreateDirectory(Path.GetDirectoryName(hook)!);
        File.WriteAllText(hook, "#!/bin/sh\n" + script + "\n");
        File.SetUnixFileMode(hook, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }

    /// <summary>What such a hook stages never reaches Git's merge commit, so the merge is still exactly what was tested.</summary>
    [Fact]
    public async Task AFileStagedByAHookDuringTheMergeIsNotInTheMerge()
    {
        if (OperatingSystem.IsWindows())
        {
            return; // Needs an executable hook file.
        }

        Create();
        Hook("pre-merge-commit", "echo sneaky > sneaky.txt; git add sneaky.txt");
        await Review();
        await Validate();

        Assert.Equal(FeatureStatus.Complete, Status);
        Assert.True(File.Exists(Path.Combine(_copy, "sneaky.txt"))); // the hook did run
        Assert.Equal(ValidationPayload.Of(Validation)!.Tree, _sandbox.Must(_copy, "rev-parse", "main^{tree}").Trim());
        Assert.DoesNotContain("sneaky", _sandbox.Must(_copy, "ls-tree", "-r", "--name-only", "main"));
    }

    /// <summary>R38: a hook that rewrites the finished merge leaves something untested on the base; DevCraft says so and does not complete.</summary>
    [Fact]
    public async Task AMergeRewrittenByAHookIsNotAccepted()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        Create();
        Hook("post-merge", "echo sneaky > sneaky.txt; git add sneaky.txt; git update-ref HEAD $(git commit-tree $(git write-tree) -p HEAD^1 -p HEAD^2 -m rewritten)");
        await Review();
        await Validate();
        await Tick();
        await Tick();

        Assert.Contains("sneaky", _sandbox.Must(_copy, "ls-tree", "-r", "--name-only", "main"));
        Assert.Equal(FeatureStatus.Approval, Status);
        Assert.True(_h.Context.FeatureMergeStates.Single().NeedsPerson);
        Assert.DoesNotContain(_h.Context.FeatureLogs, l => l.Type == LogType.Complete);
        Assert.Single(_h.Context.FeatureLogs, l => l.Content!.Contains("built and tested") && l.Content.StartsWith("Merge Locally"));
    }
}
