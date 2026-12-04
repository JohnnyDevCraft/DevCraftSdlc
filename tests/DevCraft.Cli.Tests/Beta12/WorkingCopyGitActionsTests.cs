using DevCraft.Cli.Board;
using DevCraft.Core.Configuration;

namespace DevCraft.Cli.Tests.Beta12;

/// <summary>
/// The kept Commit Code, Switch and Pull, Create Branch and Merge From behaviour (C2), ported from the legacy
/// <c>GitFeatureActionsTests</c> to <see cref="WorkingCopyGitActions"/> when the profile-file version was deleted
/// (TEST-021 refactor). Settings now come from the service and the commit message from a writer function.
/// </summary>
public sealed class WorkingCopyGitActionsTests
{
    private const string Directory = "/copies/alpha-1";
    private static readonly CommitMessageResponse Message = new(true, "Login fix.", "Fix login redirect\n\nKeep the return URL.");
    private static readonly BranchContext Feature = new(null, "WI-1234", "Fix login page");

    private readonly List<string> _prompts = [];

    [Fact]
    public void CommitCodeStagesAsksAgentForMessageCommitsAndPushesWithUpstream()
    {
        FakeGitRunner git = DirtyRepository("feature/x")
            .On("diff --cached --stat", output: " src/a.cs | 2 +-\n")
            .On("diff --cached", output: "+changed line\n")
            .On("rev-parse --abbrev-ref --symbolic-full-name @{u}", exitCode: 128, error: "no upstream");

        string notice = Actions(new FakeConsoleInteraction([]), git).CommitCode();

        string prompt = Assert.Single(_prompts);
        Assert.Contains("feature/x", prompt);
        Assert.Contains("src/a.cs | 2 +-", prompt);
        Assert.Contains("+changed line", prompt);
        Assert.True(git.Calls.IndexOf("add -A") < git.Calls.IndexOf("commit -m Fix login redirect\n\nKeep the return URL."));
        Assert.Contains("push -u origin feature/x", git.Calls);
        Assert.Contains("Committed to feature/x: Fix login redirect", notice);
        Assert.Contains("Pushed feature/x to origin and set it as the upstream.", notice);
    }

    [Fact]
    public void CommitCodeTruncatesLongDiffs()
    {
        FakeGitRunner git = DirtyRepository("main")
            .On("diff --cached --stat", output: " big.txt | 1 +\n")
            .On("diff --cached", output: new string('x', 20_000));

        Actions(new FakeConsoleInteraction([]), git).CommitCode();

        string prompt = Assert.Single(_prompts);
        Assert.Contains("truncated", prompt);
        Assert.True(prompt.Length < 15_000);
    }

    [Fact]
    public void CommitCodeWithCleanTreeCallsNoAgentAndPushesOnlyWhenAhead()
    {
        FakeGitRunner git = CleanRepository("main").On("rev-list --count @{u}..HEAD", output: "2\n");

        string notice = Actions(new FakeConsoleInteraction([]), git).CommitCode();

        Assert.Empty(_prompts);
        Assert.DoesNotContain("add -A", git.Calls);
        Assert.Contains("push", git.Calls);
        Assert.Contains("Nothing to commit.", notice);
        Assert.Contains("Pushed main to origin.", notice);
    }

    [Fact]
    public void CommitCodeWithCleanTreeAndNothingAheadDoesNotPush()
    {
        FakeGitRunner git = CleanRepository("main").On("rev-list --count @{u}..HEAD", output: "0\n");

        string notice = Actions(new FakeConsoleInteraction([]), git).CommitCode();

        Assert.DoesNotContain(git.Calls, call => call.StartsWith("push", StringComparison.Ordinal));
        Assert.Equal("Nothing to commit. main is up to date with origin.", notice);
    }

    [Fact]
    public void CommitCodeAgentFailureCommitsNothing()
    {
        FakeGitRunner git = DirtyRepository("main").On("diff --cached --stat", output: " a | 1 +\n");

        string notice = Actions(new FakeConsoleInteraction([]), git, message: new CommitMessageResponse(false, "No idea.", "")).CommitCode();

        Assert.DoesNotContain(git.Calls, call => call.StartsWith("commit", StringComparison.Ordinal));
        Assert.DoesNotContain(git.Calls, call => call.StartsWith("push", StringComparison.Ordinal));
        Assert.Equal("Commit Code failed: No idea. The changes are staged and nothing was committed.", notice);
    }

    [Fact]
    public void CommitCodeOutsideRepositoryReportsNotice()
    {
        FakeGitRunner git = new FakeGitRunner().On("rev-parse --is-inside-work-tree", exitCode: 128, error: "fatal: not a git repository");

        string notice = Actions(new FakeConsoleInteraction([]), git).CommitCode();

        Assert.Equal($"{Directory} is not a git repository.", notice);
        Assert.Single(git.Calls);
    }

    [Fact]
    public void CommitCodeOnDetachedHeadReportsNotice()
    {
        FakeGitRunner git = new FakeGitRunner().On("symbolic-ref --short -q HEAD", exitCode: 1);

        string notice = Actions(new FakeConsoleInteraction([]), git).CommitCode();

        Assert.Equal("HEAD is detached. Switch to a branch first.", notice);
    }

    [Fact]
    public void SwitchAndPullListsLocalAndOriginBranchesAndPulls()
    {
        FakeGitRunner git = CleanRepository("main")
            .On("for-each-ref --format=%(refname:short) refs/heads refs/remotes/origin", output: "develop\nmain\norigin\norigin/HEAD\norigin/develop\norigin/release\n");
        FakeConsoleInteraction console = new([], ["release"]);

        string? notice = Actions(console, git).SwitchAndPull();

        Assert.Equal(["develop", "release", "Back"], console.SelectChoices[0]);
        Assert.True(git.Calls.IndexOf("switch release") < git.Calls.IndexOf("pull --no-edit"));
        Assert.Equal("Switched to release and pulled the latest commits from origin.", notice);
    }

    [Fact]
    public void SwitchAndPullWithoutUpstreamSkipsPull()
    {
        FakeGitRunner git = CleanRepository("main")
            .On("for-each-ref --format=%(refname:short) refs/heads refs/remotes/origin", output: "local-only\nmain\n")
            .On("rev-parse --abbrev-ref --symbolic-full-name @{u}", exitCode: 128);
        FakeConsoleInteraction console = new([], ["local-only"]);

        string? notice = Actions(console, git).SwitchAndPull();

        Assert.DoesNotContain("pull --no-edit", git.Calls);
        Assert.Equal("Switched to local-only. It has no upstream on origin, so there was nothing to pull.", notice);
    }

    [Fact]
    public void SwitchAndPullWithChangesCanBeCancelled()
    {
        FakeGitRunner git = DirtyRepository("main");
        FakeConsoleInteraction console = new([], ["Cancel"]);

        string? notice = Actions(console, git).SwitchAndPull();

        Assert.Equal(["Commit Code first", "Cancel"], console.SelectChoices[0]);
        Assert.DoesNotContain(git.Calls, call => call.StartsWith("switch", StringComparison.Ordinal));
        Assert.Equal("Switch and Pull cancelled. You have uncommitted changes.", notice);
    }

    [Fact]
    public void SwitchAndPullWithChangesCommitsFirstWhenChosen()
    {
        FakeGitRunner git = DirtyRepository("main")
            .On("diff --cached --stat", output: " a | 1 +\n")
            .On("for-each-ref --format=%(refname:short) refs/heads refs/remotes/origin", output: "develop\nmain\n");
        FakeConsoleInteraction console = new([], ["Commit Code first", "develop"]);

        string? notice = Actions(console, git).SwitchAndPull();

        Assert.True(git.Calls.IndexOf("push") < git.Calls.IndexOf("switch develop"));
        Assert.Contains("Committed to main", notice);
        Assert.Contains("Switched to develop", notice);
    }

    [Fact]
    public void CreateBranchFromTemplateUsesFeatureDefaultsVariablesAndFeatureType()
    {
        GitSettings settings = Template("{adUser}/{FeatureType}/{WorkItem}-{Title}-{Team}", new() { ["adUser"] = "jdoe", ["Team"] = "INPUT", ["Unused"] = "INPUT" });
        FakeGitRunner git = CleanRepository("main").On("show-ref --verify --quiet refs/heads/jdoe/bug/1234-Fix-login-page-core", exitCode: 1);
        FakeConsoleInteraction console = new([], [WorkingCopyGitActions.UseTemplate, "bug"]);
        console.EnqueueFieldEdit(new Dictionary<string, string> { ["WorkItem"] = "1234", ["Title"] = "Fix login page", ["Team"] = "core" });

        string? notice = Actions(console, git, settings).CreateBranch(Feature);

        Assert.Equal([WorkingCopyGitActions.UseTemplate, WorkingCopyGitActions.CustomName, "Back"], console.SelectChoices[0]);
        Assert.Equal(["enabler", "bug", "story"], console.SelectChoices[1]);
        Assert.Equal(["WorkItem", "Title", "Team"], console.FieldEditFields[0].Select(field => field.Key));
        Assert.Equal(["WI-1234", "Fix login page", ""], console.FieldEditFields[0].Select(field => field.InitialValue));
        Assert.Equal("jdoe/bug/1234-Fix-login-page-core", console.ValueEditInitialValues[0]);
        Assert.Contains("check-ref-format --branch jdoe/bug/1234-Fix-login-page-core", git.Calls);
        Assert.Contains("switch -c jdoe/bug/1234-Fix-login-page-core", git.Calls);
        Assert.Equal("Created branch jdoe/bug/1234-Fix-login-page-core from main and switched to it.", notice);
    }

    [Fact]
    public void CreateBranchOffersTheFeaturesAssignedBranchFirst()
    {
        FakeGitRunner git = CleanRepository("main").On("show-ref --verify --quiet refs/heads/john/story/WI-1-x", exitCode: 1);
        FakeConsoleInteraction console = new([], [WorkingCopyGitActions.UseAssigned("john/story/WI-1-x")]);
        console.EnqueueValueEdit("john/story/WI-1-x");

        string? notice = Actions(console, git).CreateBranch(Feature with { AssignedBranch = "john/story/WI-1-x" });

        Assert.Equal(WorkingCopyGitActions.UseAssigned("john/story/WI-1-x"), console.SelectChoices[0][0]);
        Assert.Equal("john/story/WI-1-x", console.ValueEditInitialValues[0]);
        Assert.Equal("Created branch john/story/WI-1-x from main and switched to it.", notice);
    }

    [Fact]
    public void CreateBranchPromptsForTemplateTokensWithoutVariables()
    {
        FakeGitRunner git = CleanRepository("main").On("show-ref --verify --quiet refs/heads/s12/Thing", exitCode: 1);
        FakeConsoleInteraction console = new([], [WorkingCopyGitActions.UseTemplate]);
        console.EnqueueFieldEdit(new Dictionary<string, string> { ["Sprint"] = "s12", ["Title"] = "Thing" });

        string? notice = Actions(console, git, Template("{Sprint}/{Title}", [])).CreateBranch(Feature);

        Assert.Equal(["Sprint", "Title"], console.FieldEditFields[0].Select(field => field.Key));
        Assert.Equal("Created branch s12/Thing from main and switched to it.", notice);
    }

    [Fact]
    public void CreateBranchWithoutTemplateExplainsHowToSetOne()
    {
        FakeConsoleInteraction console = new([], [WorkingCopyGitActions.UseTemplate]);

        string? notice = Actions(console, CleanRepository("main")).CreateBranch(Feature);

        Assert.Equal(WorkingCopyGitActions.NoTemplate, notice);
    }

    [Fact]
    public void CreateBranchCustomInvalidNameCreatesNothing()
    {
        FakeGitRunner git = CleanRepository("main").On("check-ref-format --branch bad..name", exitCode: 1);
        FakeConsoleInteraction console = new([], [WorkingCopyGitActions.CustomName]);
        console.EnqueueValueEdit("bad..name");

        string? notice = Actions(console, git).CreateBranch(Feature);

        Assert.DoesNotContain(git.Calls, call => call.StartsWith("switch", StringComparison.Ordinal));
        Assert.Equal("bad..name is not a valid branch name. Branch was not created.", notice);
    }

    [Fact]
    public void CreateBranchRejectsExistingBranch()
    {
        FakeConsoleInteraction console = new([], [WorkingCopyGitActions.CustomName]);
        console.EnqueueValueEdit("develop");

        string? notice = Actions(console, CleanRepository("main")).CreateBranch(Feature);

        Assert.Equal("Branch develop already exists. Branch was not created.", notice);
    }

    [Fact]
    public void CreateBranchCancelledFormCreatesNothing()
    {
        FakeGitRunner git = CleanRepository("main");
        FakeConsoleInteraction console = new([], [WorkingCopyGitActions.UseTemplate]);
        console.EnqueueFieldEdit(new Dictionary<string, string> { ["Title"] = "x" }, saved: false);

        string? notice = Actions(console, git, Template("{Title}", [])).CreateBranch(Feature);

        Assert.Equal("Branch was not created.", notice);
        Assert.DoesNotContain(git.Calls, call => call.StartsWith("switch", StringComparison.Ordinal));
    }

    [Fact]
    public void MergeFromCommitsSwitchesPullsReturnsAndMerges()
    {
        FakeGitRunner git = DirtyRepository("feature/x")
            .On("diff --cached --stat", output: " a | 1 +\n")
            .On("for-each-ref --format=%(refname:short) refs/heads refs/remotes/origin", output: "feature/x\nmain\n");
        FakeConsoleInteraction console = new([], ["main"]);

        string? notice = Actions(console, git).MergeFrom();

        List<string> sequence = git.Calls.Where(call =>
            call.StartsWith("commit", StringComparison.Ordinal) ||
            call.StartsWith("switch", StringComparison.Ordinal) ||
            call.StartsWith("pull", StringComparison.Ordinal) ||
            call.StartsWith("merge", StringComparison.Ordinal) ||
            call.StartsWith("push", StringComparison.Ordinal)).ToList();
        Assert.Equal(["commit -m Fix login redirect\n\nKeep the return URL.", "switch main", "pull --no-edit", "switch feature/x", "merge --no-edit main"], sequence);
        Assert.Equal(["main", "Back"], console.SelectChoices[0]);
        Assert.Contains("Committed to feature/x", notice);
        Assert.Contains("Merged main into feature/x.", notice);
    }

    [Fact]
    public void MergeFromReportsConflictsAndStaysOnOriginalBranch()
    {
        FakeGitRunner git = CleanRepository("feature/x")
            .On("for-each-ref --format=%(refname:short) refs/heads refs/remotes/origin", output: "feature/x\nmain\n")
            .On("merge --no-edit main", exitCode: 1, output: "CONFLICT (content)")
            .On("diff --name-only --diff-filter=U", output: "src/a.cs\nsrc/b.cs\n");
        FakeConsoleInteraction console = new([], ["main"]);

        string? notice = Actions(console, git).MergeFrom();

        Assert.Equal("switch feature/x", git.Calls.Last(call => call.StartsWith("switch", StringComparison.Ordinal)));
        Assert.DoesNotContain(git.Calls, call => call.Contains("--abort", StringComparison.Ordinal) || call.StartsWith("reset", StringComparison.Ordinal));
        Assert.Equal("Merging main into feature/x stopped with conflicts in: src/a.cs, src/b.cs. Resolve them and commit.", notice);
    }

    [Fact]
    public void MergeFromReturnsToOriginalBranchWhenPullFails()
    {
        FakeGitRunner git = CleanRepository("feature/x")
            .On("for-each-ref --format=%(refname:short) refs/heads refs/remotes/origin", output: "feature/x\nmain\n")
            .On("pull --no-edit", exitCode: 1, error: "fatal: Need to specify how to reconcile divergent branches.");
        FakeConsoleInteraction console = new([], ["main"]);

        string? notice = Actions(console, git).MergeFrom();

        Assert.Equal("switch feature/x", git.Calls.Last());
        Assert.Equal("Pull of main failed: fatal: Need to specify how to reconcile divergent branches. Returned to feature/x; nothing was merged.", notice);
    }

    [Fact]
    public void WorksAgainstRealRepositoryWithOrigin()
    {
        using TestDirectory root = new();
        string origin = Path.Combine(root.Path, "origin.git");
        string work = Path.Combine(root.Path, "work");
        ProcessGitRunner git = new();
        Assert.Equal(0, git.Run(root.Path, ["-c", "init.defaultBranch=main", "init", "--bare", "--quiet", origin]).ExitCode);
        Assert.Equal(0, git.Run(root.Path, ["-c", "init.defaultBranch=main", "init", "--quiet", work]).ExitCode);
        git.Run(work, ["config", "user.email", "test@example.com"]);
        git.Run(work, ["config", "user.name", "Test"]);
        git.Run(work, ["config", "commit.gpgsign", "false"]);
        git.Run(work, ["remote", "add", "origin", origin]);
        File.WriteAllText(Path.Combine(work, "a.txt"), "one\n");
        FakeConsoleInteraction console = new([], [WorkingCopyGitActions.CustomName, "main", "topic/b"]);
        console.EnqueueValueEdit("topic/b");
        WorkingCopyGitActions actions = new(console, git, work, new GitSettings(), [], _ => new CommitMessageResponse(true, "", "Add a"));

        string committed = actions.CommitCode();
        string? created = actions.CreateBranch(Feature);
        File.WriteAllText(Path.Combine(work, "b.txt"), "two\n");
        string committedOnTopic = actions.CommitCode();
        string? switched = actions.SwitchAndPull();
        string? merged = actions.MergeFrom();

        Assert.Equal("Committed to main: Add a. Pushed main to origin and set it as the upstream.", committed);
        Assert.Equal("Created branch topic/b from main and switched to it.", created);
        Assert.Equal("Committed to topic/b: Add a. Pushed topic/b to origin and set it as the upstream.", committedOnTopic);
        Assert.Equal("Switched to main and pulled the latest commits from origin.", switched);
        Assert.Equal("Merged topic/b into main.", merged);
        Assert.True(File.Exists(Path.Combine(work, "b.txt")));
        Assert.Equal("main", git.Run(work, ["rev-parse", "--abbrev-ref", "HEAD"]).StandardOutput.Trim());
    }

    private WorkingCopyGitActions Actions(FakeConsoleInteraction console, FakeGitRunner git, GitSettings? settings = null, CommitMessageResponse? message = null) =>
        new(console, git, Directory, settings ?? new GitSettings(), ["enabler", "bug", "story"], prompt =>
        {
            _prompts.Add(prompt);
            return message ?? Message;
        });

    private static GitSettings Template(string template, Dictionary<string, string> variables) =>
        new() { BranchTemplate = template, BranchVariables = variables };

    private static FakeGitRunner CleanRepository(string branch) =>
        new FakeGitRunner().On("symbolic-ref --short -q HEAD", output: $"{branch}\n");

    private static FakeGitRunner DirtyRepository(string branch) =>
        CleanRepository(branch)
            .On("status --porcelain", output: " M src/a.cs\n")
            .On("status --porcelain", output: string.Empty);
}
