using DevCraft.Core.Automation;
using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using DevCraft.Core.Workflow;

namespace DevCraft.Core.Tests;

public class WorkInitTests
{
    private sealed class World : IDisposable
    {
        public World()
        {
            Db = Dir.CreateContext();
            Options = new AutomationOptions
            {
                DataFolder = Dir.Path,
                ApiToken = "t",
                BuiltInAgents = new BuiltInAgentChoice("Claude Code", "sonnet", "medium"),
            };
            System = new AgentSystem { Name = "Claude Code", Executable = "claude", Arguments = "-p", ModelArg = "--model", ThinkingLevelArg = "--effort" };
            Model = new AgentSystemModel { Name = "sonnet", Value = "sonnet", AgentSystem = System };
            Group = new RepoGroup { Name = "A", Path = Path.Combine(Dir.Path, "a"), SortOrder = 1 };
            Api = new Project { Name = "Api", RemoteRepoUrl = "https://example.test/api" };
            Web = new Project { Name = "Web", RemoteRepoUrl = "https://example.test/web" };
            Db.AgentSystems.Add(System);
            Db.Repos.Add(new Repo { Project = Api, RepoGroup = Group, FolderName = "api" });
            Db.Repos.Add(new Repo { Project = Web, RepoGroup = Group, FolderName = "web" });
            Db.Skills.Add(new Skill { Name = "Jira WorkItem Dossier", Content = "Use jira issue view." });
            Db.SaveChanges();
        }

        public TestDirectory Dir { get; } = new();
        public DevCraftDbContext Db { get; }
        public AutomationOptions Options { get; }
        public FakeClock Clock { get; } = new();
        public FakeAgentLauncher Launcher { get; } = new();
        public FakeGitInspector Git { get; } = new();
        public AgentSystem System { get; }
        public AgentSystemModel Model { get; }
        public RepoGroup Group { get; }
        public Project Api { get; }
        public Project Web { get; }

        public AutomationEngine Engine() =>
            new(Db, Options, Clock, Launcher, Git, new PullRequestService(new FakeShellRunner()), new AgentPromptBuilder(Options));

        public (WorkItem Item, AgentRun Run) StartedInit(AutomationLevel automation = AutomationLevel.None, WorkItemSystem system = WorkItemSystem.Jira)
        {
            var workflow = new WorkItemWorkflow(Db, Clock);
            var item = workflow.Create(new WorkItem { Name = "Login", System = system, ExternalId = "PROJ-1", AutomationLevel = automation });
            workflow.MarkReady(item.Id);
            Engine().TickAsync().GetAwaiter().GetResult();
            return (item, Db.AgentRuns.Single(r => r.Kind == AgentRunKind.WorkInit));
        }

        public WorkInitResult Plan() => new(
            Dossier: "# Dossier\nEverything about PROJ-1.",
            Description: "Users sign in.",
            ReproSteps: null,
            AcceptanceCriteria: "- Sign in works",
            Projects: [new WorkInitProject(Api.Id, true), new WorkInitProject(Web.Id, false)],
            Features: [new WorkInitFeature(Api.Id, "Login API", "Endpoints", "# Spec")]);

        public void Dispose()
        {
            Db.Dispose();
            Dir.Dispose();
        }
    }

    [Fact]
    public void CompleteWorkInit_StoresFieldsAndPlan_WorkItemStaysReady()
    {
        using var w = new World();
        var (item, run) = w.StartedInit();

        var result = new AgentRunReporter(w.Db, w.Clock).CompleteWorkInit(run.Id, w.Plan());

        Assert.True(result.Ok, result.Error);
        var loaded = w.Db.WorkItems.Single(x => x.Id == item.Id);
        Assert.Equal("# Dossier\nEverything about PROJ-1.", loaded.Dossier);
        Assert.Equal("Users sign in.", loaded.Description);
        Assert.Equal("- Sign in works", loaded.AcceptanceCriteria);
        Assert.NotNull(loaded.InitPlan);
        Assert.Equal(WorkItemStatus.Ready, loaded.Status);
        Assert.Empty(w.Db.Features);
    }

    [Fact]
    public async Task Tick_PlanWithAvailableGroup_CreatesAssignedFeaturesWithDossier()
    {
        using var w = new World();
        var (item, run) = w.StartedInit();
        new AgentRunReporter(w.Db, w.Clock).CompleteWorkInit(run.Id, w.Plan());

        await w.Engine().TickAsync();

        var feature = w.Db.Features.Single();
        Assert.Equal("Login API", feature.Name);
        Assert.Equal(w.Api.Id, feature.ProjectId);
        Assert.Equal(w.Db.Repos.Single(r => r.ProjectId == w.Api.Id).Id, feature.RepoId);
        Assert.Contains(w.Db.FeatureDocs, d => d.FeatureId == feature.Id && d.Type == FileType.WorkItemDossier && d.Contents.StartsWith("# Dossier"));
        Assert.Contains(w.Db.FeatureDocs, d => d.FeatureId == feature.Id && d.Type == FileType.Spec);
        var loaded = w.Db.WorkItems.Single(x => x.Id == item.Id);
        Assert.Equal(WorkItemStatus.InProgress, loaded.Status);
        Assert.Null(loaded.InitPlan);
        Assert.Contains(w.Db.WorkItemProjects, p => p.ProjectId == w.Web.Id && !p.Writes);
    }

    [Fact]
    public async Task Tick_FullAutomation_StartsFirstStepInTheSamePass()
    {
        using var w = new World();
        w.Db.Agents.Add(new Agent { Name = "Discovery", System = w.System, Model = w.Model, Status = FeatureStatus.Discovery });
        w.Db.SaveChanges();
        var (_, run) = w.StartedInit(AutomationLevel.Full);
        new AgentRunReporter(w.Db, w.Clock).CompleteWorkInit(run.Id, w.Plan());
        w.Launcher.ExitAll();

        await w.Engine().TickAsync();

        Assert.Contains(w.Db.AgentRuns, r => r.Kind == AgentRunKind.StepAgent && r.Status == FeatureStatus.Discovery);
    }

    [Fact]
    public async Task Tick_NoAvailableGroup_WaitsWithoutRerunningInit_ThenAssignsLater()
    {
        using var w = new World();
        var (item, run) = w.StartedInit();
        new AgentRunReporter(w.Db, w.Clock).CompleteWorkInit(run.Id, w.Plan());
        w.Launcher.ExitAll();
        var webPath = Path.Combine(w.Group.Path, "web");
        w.Git.Branches[webPath] = "someone/else";

        var report = await w.Engine().TickAsync();

        Assert.Empty(w.Db.Features);
        Assert.Contains(item.Id, report.WaitingForRepoGroup);
        Assert.Single(w.Db.AgentRuns.Where(r => r.Kind == AgentRunKind.WorkInit));

        w.Git.Branches[webPath] = "main";
        await w.Engine().TickAsync();

        Assert.Single(w.Db.Features);
        Assert.Equal(WorkItemStatus.InProgress, w.Db.WorkItems.Single(x => x.Id == item.Id).Status);
    }

    [Fact]
    public void CompleteWorkInit_FeatureForUnknownProject_IsRejected()
    {
        using var w = new World();
        var (_, run) = w.StartedInit();
        var plan = w.Plan() with { Features = [new WorkInitFeature(Guid.NewGuid(), "X", null, null)] };

        Assert.False(new AgentRunReporter(w.Db, w.Clock).CompleteWorkInit(run.Id, plan).Ok);
    }

    [Fact]
    public void WorkInitPrompt_TrackerItem_IncludesDossierSkillAndSteps()
    {
        using var w = new World();
        var (item, run) = w.StartedInit();

        var prompt = File.ReadAllText(w.Launcher.Launches.Single().PromptFile);

        Assert.Contains("Use jira issue view.", prompt);
        Assert.Contains("dossier", prompt, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("acceptanceCriteria", prompt);
        Assert.Contains(w.Api.Id.ToString(), prompt);
        Assert.Contains($"/api/runs/{run.Id}/work-init", prompt);
    }

    [Fact]
    public void WorkInitPrompt_AdHoc_SkipsTheDossierStep()
    {
        using var w = new World();
        w.StartedInit(system: WorkItemSystem.AdHoc);

        var prompt = File.ReadAllText(w.Launcher.Launches.Single().PromptFile);

        Assert.Contains("ad hoc", prompt, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Use jira issue view.", prompt);
    }
}
