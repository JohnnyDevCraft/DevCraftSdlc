using DevCraft.Core.Automation;
using DevCraft.Core.Data;
using DevCraft.Core.Domain;

namespace DevCraft.Core.Tests;

public class ImportFromUrlTests
{
    private sealed class World : IDisposable
    {
        public World()
        {
            Db = Dir.CreateContext();
            Options = new AutomationOptions { DataFolder = Dir.Path, ApiToken = "t" };
            System = new AgentSystem { Name = "Claude Code", Executable = "claude", Arguments = "-p", ModelArg = "--model", ThinkingLevelArg = "--effort" };
            Model = new AgentSystemModel { Name = "sonnet", Value = "sonnet", AgentSystem = System };
            Level = new AgentThinkingLevel { Name = "low", Value = "low", AgentSystem = System };
            Other = new AgentSystem { Name = "Codex", Executable = "codex" };
            OtherModel = new AgentSystemModel { Name = "gpt", Value = "gpt", AgentSystem = Other };
            Db.AgentSystems.AddRange(System, Other);
            Db.AgentSystemModels.AddRange(Model, OtherModel);
            Db.AgentThinkingLevels.Add(Level);
            Db.Skills.Add(new Skill { Name = "Trello WorkItem Dossier", Content = "Read the card with curl and TRELLO_KEY." });
            Db.SaveChanges();
        }

        public TestDirectory Dir { get; } = new();
        public DevCraftDbContext Db { get; }
        public AutomationOptions Options { get; }
        public FakeAgentLauncher Launcher { get; } = new();
        public AgentSystem System { get; }
        public AgentSystemModel Model { get; }
        public AgentThinkingLevel Level { get; }
        public AgentSystem Other { get; }
        public AgentSystemModel OtherModel { get; }

        public AutomationEngine Engine() =>
            new(Db, Options, new FakeClock(), Launcher, Launcher, new FakeGitInspector(), new PullRequestService(new FakeShellRunner()), new AgentPromptBuilder(Options));

        public void Dispose()
        {
            Db.Dispose();
            Dir.Dispose();
        }
    }

    [Fact]
    public void StartImportFromUrl_CreatesWorkItemAndRunsChosenAgent()
    {
        using var w = new World();

        var result = w.Engine().StartImportFromUrl(WorkItemSystem.Trello, "https://trello.com/c/AbCd1234/7-login", w.System.Id, w.Model.Id, w.Level.Id);

        Assert.True(result.Ok, result.Error);
        var item = w.Db.WorkItems.Single(x => x.Id == result.WorkItemId);
        Assert.Equal(WorkItemSystem.Trello, item.System);
        Assert.Equal("https://trello.com/c/AbCd1234/7-login", item.ExternalUrl);
        Assert.Equal(AutomationLevel.None, item.AutomationLevel);
        Assert.Equal(WorkItemStatus.Unapproved, item.Status);
        var launch = w.Launcher.Launches.Single();
        Assert.Equal("sonnet", launch.Model);
        Assert.Equal("low", launch.ThinkingLevel);
        var prompt = File.ReadAllText(launch.PromptFile);
        Assert.Contains("https://trello.com/c/AbCd1234/7-login", prompt);
        Assert.Contains("Read the card with curl and TRELLO_KEY.", prompt);
        Assert.Contains($"/api/runs/{result.RunId}/import", prompt);
        Assert.Equal(AgentRunKind.Import, w.Db.AgentRuns.Single().Kind);
    }

    [Fact]
    public void StartImportFromUrl_NoSkill_UsesBuiltInInstructions()
    {
        using var w = new World();

        var result = w.Engine().StartImportFromUrl(WorkItemSystem.Jira, "https://example.atlassian.net/browse/PROJ-9", w.System.Id, w.Model.Id, null);

        Assert.True(result.Ok, result.Error);
        var prompt = File.ReadAllText(w.Launcher.Launches.Single().PromptFile);
        Assert.Contains("JIRA_API_TOKEN", prompt);
    }

    [Theory]
    [InlineData("not a url")]
    [InlineData("ftp://example.test/x")]
    public void StartImportFromUrl_BadUrl_IsRejected(string url)
    {
        using var w = new World();

        var result = w.Engine().StartImportFromUrl(WorkItemSystem.Jira, url, w.System.Id, w.Model.Id, null);

        Assert.False(result.Ok);
        Assert.Empty(w.Db.WorkItems);
    }

    [Fact]
    public void StartImportFromUrl_ModelOfAnotherSystem_IsRejected()
    {
        using var w = new World();

        var result = w.Engine().StartImportFromUrl(WorkItemSystem.Jira, "https://example.atlassian.net/browse/PROJ-9", w.System.Id, w.OtherModel.Id, null);

        Assert.False(result.Ok);
        Assert.Empty(w.Launcher.Launches);
    }

    [Fact]
    public void StartImportFromUrl_AdHoc_IsRejected()
    {
        using var w = new World();

        Assert.False(w.Engine().StartImportFromUrl(WorkItemSystem.AdHoc, "https://example.test/x", w.System.Id, w.Model.Id, null).Ok);
    }

    [Fact]
    public void CompleteImport_FillsNameDescriptionAndIds()
    {
        using var w = new World();
        var result = w.Engine().StartImportFromUrl(WorkItemSystem.Trello, "https://trello.com/c/AbCd1234/7-login", w.System.Id, w.Model.Id, null);

        new AgentRunReporter(w.Db, new FakeClock()).CompleteImport(result.RunId!.Value,
            new ImportResult("AbCd1234", "https://trello.com/c/AbCd1234", "Login page", "Users sign in.", null, null, null));

        var item = w.Db.WorkItems.Single();
        Assert.Equal("Login page", item.Name);
        Assert.Equal("Users sign in.", item.Description);
        Assert.Equal("AbCd1234", item.ExternalId);
        Assert.Equal("https://trello.com/c/AbCd1234", item.ExternalUrl);
    }

    [Fact]
    public void CompleteImport_ClearsLastErrorAndTime()
    {
        using var w = new World();
        var started = w.Engine().StartImportFromUrl(WorkItemSystem.Trello, "https://trello.com/c/AbCd1234/7-login", w.System.Id, w.Model.Id, null);
        w.Db.WorkItems.Single(x => x.Id == started.WorkItemId).SetError("earlier failure", DateTime.UtcNow);
        w.Db.SaveChanges();

        var result = new AgentRunReporter(w.Db, new FakeClock()).CompleteImport(started.RunId!.Value, new ImportResult("AbCd1234", null, "Login", null, null, null, null));

        Assert.True(result.Ok, result.Error);
        var item = w.Db.WorkItems.Single(x => x.Id == started.WorkItemId);
        Assert.Null(item.LastError);
        Assert.Null(item.LastErrorAt);
    }
}
