using DevCraft.Cli.Board;
using DevCraft.Core.Configuration;
using DevCraft.Core.Domain;

namespace DevCraft.Cli.Tests.Beta12;

/// <summary>
/// Beta 12 TEST-021: the kept Git actions run in the Feature's working copy, read the branch template from
/// <c>GET /api/settings</c> and are hidden while an agent runs (TASK-027).
/// </summary>
public sealed class GitFeatureActionsTests : IDisposable
{
    private readonly string _copy = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "devcraft-copy-" + Guid.NewGuid().ToString("N"))).FullName;
    private readonly string _launch = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "devcraft-launch-" + Guid.NewGuid().ToString("N"))).FullName;

    public void Dispose()
    {
        Directory.Delete(_copy, recursive: true);
        Directory.Delete(_launch, recursive: true);
    }

    [Fact]
    public void UsesWorkingCopyNotCwd()
    {
        var card = BoardTestData.Card("Copy feature", FeatureStatus.Implementation, workingCopy: _copy);
        var (session, tools, _) = Arrange(new AppConfig(), ["develop"]);
        tools.Git.On("symbolic-ref --short -q HEAD", output: "main\n")
            .On("for-each-ref --format=%(refname:short) refs/heads refs/remotes/origin", output: "develop\nmain\n");

        new FeatureGitActions(session, tools.Tools).Run(FeatureGitActions.SwitchAndPull, card);

        Assert.NotEmpty(tools.Git.Calls);
        Assert.All(tools.Git.Calls, call => Assert.Equal(_copy, call.WorkingDirectory));
        Assert.Contains(tools.Git.Calls, call => call.Arguments == "switch develop");
    }

    /// <summary>
    /// The launch folder may be another Feature's busy working copy, so a card with no copy of its own never falls back
    /// to it (C2: Git actions never run in a copy an agent is using).
    /// </summary>
    [Fact]
    public void NotOfferedWithoutWorkingCopy()
    {
        var card = BoardTestData.Card("No copy", FeatureStatus.Implementation);
        var (session, tools, api) = Arrange(new AppConfig(), []);

        new FeatureGitActions(session, tools.Tools).Run(FeatureGitActions.CommitCode, card);

        Assert.DoesNotContain(CardMenu.Choices(card, includeDetails: true), c => FeatureGitActions.All.Contains(c));
        Assert.Empty(tools.Git.Calls);
        Assert.Empty(api.Requests);
        Assert.Contains(FeatureGitActions.NoWorkingCopy, ((FakeConsoleInteraction)session.Console).StatusMessages);
    }

    [Fact]
    public void ReadsBranchTemplateFromApiSettings()
    {
        var settings = new AppConfig
        {
            Git = new GitSettings { BranchTemplate = "{adUser}/{FeatureType}/{WorkItem}-{Title}", BranchVariables = new() { ["adUser"] = "jdoe" } },
            FeatureTypes = ["bug", "story"],
        };
        var card = BoardTestData.Card("Login", FeatureStatus.Implementation, workingCopy: _copy);
        var (session, tools, api) = Arrange(settings, [WorkingCopyGitActions.UseTemplate, "story"]);
        tools.Git.On("symbolic-ref --short -q HEAD", output: "main\n")
            .On("show-ref --verify --quiet refs/heads/jdoe/story/WI-1-Fix-login", exitCode: 1);
        var console = (FakeConsoleInteraction)session.Console;
        console.EnqueueFieldEdit(new Dictionary<string, string> { ["WorkItem"] = "WI-1", ["Title"] = "Fix login" });

        new FeatureGitActions(session, tools.Tools).Run(FeatureGitActions.CreateBranch, card);

        Assert.Single(api.Sent("GET", "/api/settings"));
        Assert.Equal(["bug", "story"], console.SelectChoices[1]);
        Assert.Equal(["WI-1", "Work item one"], console.FieldEditFields[0].Select(f => f.InitialValue));
        Assert.Contains(tools.Git.Calls, call => call.Arguments == "switch -c jdoe/story/WI-1-Fix-login");
        Assert.Contains("Created branch jdoe/story/WI-1-Fix-login from main and switched to it.", console.StatusMessages);
    }

    [Fact]
    public void MissingGitReported()
    {
        var card = BoardTestData.Card("Copy feature", FeatureStatus.Implementation, workingCopy: _copy);
        var (session, tools, _) = Arrange(new AppConfig(), ["develop"]);
        tools.Git.Throws = new InvalidOperationException("Git is not installed or is not on your PATH.");

        new FeatureGitActions(session, tools.Tools).Run(FeatureGitActions.SwitchAndPull, card);

        Assert.Contains("Git is not installed or is not on your PATH.", ((FakeConsoleInteraction)session.Console).StatusMessages);
    }

    [Fact]
    public void HiddenWhileAgentRunning()
    {
        var card = BoardTestData.Card("Busy", FeatureStatus.Implementation, isActive: true, workingCopy: _copy);
        var (session, tools, api) = Arrange(new AppConfig(), []);

        var choices = CardMenu.Choices(card, includeDetails: true);
        new FeatureGitActions(session, tools.Tools).Run(FeatureGitActions.CommitCode, card);

        Assert.DoesNotContain(choices, c => FeatureGitActions.All.Contains(c));
        Assert.Contains(FeatureGitActions.CommitCode, CardMenu.Choices(card with { IsActive = false }, includeDetails: true));
        Assert.Empty(tools.Git.Calls);
        Assert.Empty(api.Requests);
    }

    private (DevCraft.Cli.Menus.CliSession Session, FeatureToolsForTests Tools, FakeApi Api) Arrange(AppConfig settings, string[] selections)
    {
        var api = new FakeApi().On("GET", "/api/settings", settings);
        var console = new FakeConsoleInteraction([], selections);
        return (CliSessions.Create(api, console, directory: _launch), FeatureToolsForTests.Create(), api);
    }
}
