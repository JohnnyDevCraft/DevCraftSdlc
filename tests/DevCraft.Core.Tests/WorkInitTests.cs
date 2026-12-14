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
            new(Db, Options, Clock, Launcher, Launcher, Git, new PullRequestService(new FakeShellRunner()), new AgentPromptBuilder(Options));

        public (WorkItem Item, AgentRun Run) StartedInit(AutomationLevel automation = AutomationLevel.None, WorkItemSystem system = WorkItemSystem.Jira)
        {
            var workflow = new WorkItemWorkflow(Db, Clock);
            var item = workflow.Create(new WorkItem { Name = "Login", System = system, ExternalId = "PROJ-1", AutomationLevel = automation });
            var links = new WorkItemProjectWorkflow(Db, Clock);
            links.Add(item.Id, Api.Id, writes: true);
            links.Add(item.Id, Web.Id, writes: false);
            Assert.True(workflow.MarkReady(item.Id).Ok);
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

    private static WorkflowResult Report(World w, AgentRun run, WorkInitResult plan) => new AgentRunReporter(w.Db, w.Clock).CompleteWorkInit(run.Id, plan);

    [Fact]
    public void WorkInitPrompt_ListsWorkItemProjectsAndRules()
    {
        using var w = new World();
        w.StartedInit();

        var prompt = File.ReadAllText(w.Launcher.Launches.Single().PromptFile);

        Assert.Contains("## This Work Item's Projects", prompt);
        Assert.Contains($"`{w.Api.Id}` Api - Writes", prompt);
        Assert.Contains($"`{w.Web.Id}` Web - Reference Only", prompt);
        Assert.Contains("Never remove a Project from this list", prompt);
        Assert.Contains("exactly one Feature for each Writes Project", prompt);
    }

    [Fact]
    public void CompleteWorkInit_RejectsDroppedLink()
    {
        using var w = new World();
        var (_, run) = w.StartedInit();

        var result = Report(w, run, w.Plan() with { Projects = [new WorkInitProject(w.Api.Id, true)] });

        Assert.False(result.Ok);
        Assert.Contains("Web", result.Error);
    }

    [Fact]
    public void CompleteWorkInit_RejectsReferenceOnlyToWrites()
    {
        using var w = new World();
        var (_, run) = w.StartedInit();
        var plan = w.Plan() with
        {
            Projects = [new WorkInitProject(w.Api.Id, true), new WorkInitProject(w.Web.Id, true)],
            Features = [new WorkInitFeature(w.Api.Id, "Login API", null, null), new WorkInitFeature(w.Web.Id, "Login page", null, null)],
        };

        var result = Report(w, run, plan);

        Assert.False(result.Ok);
        Assert.Contains("Reference Only", result.Error);
    }

    [Fact]
    public void CompleteWorkInit_RejectsFeatureOnReferenceOnlyProject()
    {
        using var w = new World();
        var (_, run) = w.StartedInit();
        var plan = w.Plan() with { Features = [new WorkInitFeature(w.Api.Id, "Login API", null, null), new WorkInitFeature(w.Web.Id, "Page", null, null)] };

        Assert.False(Report(w, run, plan).Ok);
    }

    [Fact]
    public void CompleteWorkInit_RejectsWritesLinkWithoutExactlyOneFeature()
    {
        using var w = new World();
        var (_, run) = w.StartedInit();

        Assert.False(Report(w, run, w.Plan() with { Features = [] }).Ok);
        Assert.False(Report(w, run, w.Plan() with
        {
            Features = [new WorkInitFeature(w.Api.Id, "One", null, null), new WorkInitFeature(w.Api.Id, "Two", null, null)],
        }).Ok);
    }

    [Fact]
    public void CompleteWorkInit_RejectsAllReferenceOnlyPlan()
    {
        using var w = new World();
        var (item, run) = w.StartedInit();
        var plan = w.Plan() with { Projects = [new WorkInitProject(w.Api.Id, false), new WorkInitProject(w.Web.Id, false)], Features = [] };

        var result = Report(w, run, plan);

        Assert.False(result.Ok);
        Assert.Equal("At least one Project must stay Writes.", result.Error);
        Assert.True(w.Db.WorkItemProjects.Single(p => p.WorkItemId == item.Id && p.ProjectId == w.Api.Id).Writes);
    }

    [Fact]
    public void CompleteWorkInit_AddsAgentProjectsImmediately()
    {
        using var w = new World();
        var (item, run) = w.StartedInit();
        var docs = new Project { Name = "Docs", RemoteRepoUrl = "https://example.test/docs" };
        w.Db.Projects.Add(docs);
        w.Db.SaveChanges();
        var plan = w.Plan() with
        {
            Projects = [new WorkInitProject(w.Api.Id, true), new WorkInitProject(w.Web.Id, false), new WorkInitProject(docs.Id, true)],
            Features = [new WorkInitFeature(w.Api.Id, "Login API", null, null), new WorkInitFeature(docs.Id, "Login docs", null, null)],
        };

        Assert.True(Report(w, run, plan).Ok);

        var added = w.Db.WorkItemProjects.Single(p => p.WorkItemId == item.Id && p.ProjectId == docs.Id);
        Assert.True(added.Writes);
        Assert.Equal(ProjectLinkSource.Agent, added.AddedBy);
        Assert.Equal(ProjectLinkSource.Operator, w.Db.WorkItemProjects.Single(p => p.WorkItemId == item.Id && p.ProjectId == w.Api.Id).AddedBy);
        Assert.Empty(w.Db.Features);
        Assert.Equal(2, WorkInitPlan.FromJson(w.Db.WorkItems.Single(x => x.Id == item.Id).InitPlan)!.Features.Count);
    }

    [Fact]
    public void CompleteWorkInit_MarksDowngradeChangedByAgent()
    {
        using var w = new World();
        var (item, run) = w.StartedInit();
        new WorkItemProjectWorkflow(w.Db, w.Clock);
        var link = w.Db.WorkItemProjects.Single(p => p.WorkItemId == item.Id && p.ProjectId == w.Web.Id);
        link.Writes = true;
        w.Db.SaveChanges();

        Assert.True(Report(w, run, w.Plan()).Ok);

        link = w.Db.WorkItemProjects.Single(p => p.WorkItemId == item.Id && p.ProjectId == w.Web.Id);
        Assert.False(link.Writes);
        Assert.True(link.ChangedByAgent);
    }

    [Fact]
    public async Task AssignInitPlans_UsesWorkItemProjects()
    {
        using var w = new World();
        var (item, run) = w.StartedInit();
        Report(w, run, w.Plan());
        w.Launcher.ExitAll();
        var webPath = Path.Combine(w.Group.Path, "web");
        w.Git.Dirty.Add(webPath);

        var report = await w.Engine().TickAsync();

        Assert.Empty(w.Db.Features);
        Assert.Contains(item.Id, report.WaitingForRepoGroup);
        Assert.Equal(2, w.Db.WorkItemProjects.Count(p => p.WorkItemId == item.Id));
    }

    [Fact]
    public async Task EditWhileWaiting_ClearsPlanSoInitReruns()
    {
        using var w = new World();
        var (item, run) = w.StartedInit();
        Report(w, run, w.Plan());
        w.Launcher.ExitAll();
        w.Git.Dirty.Add(Path.Combine(w.Group.Path, "web"));
        await w.Engine().TickAsync();
        Assert.NotNull(w.Db.WorkItems.Single(x => x.Id == item.Id).InitPlan);

        var result = new WorkItemProjectWorkflow(w.Db, w.Clock).Remove(item.Id, w.Web.Id);

        Assert.True(result.Ok, result.Error);
        Assert.Null(w.Db.WorkItems.Single(x => x.Id == item.Id).InitPlan);
        await w.Engine().TickAsync();
        Assert.Equal(2, w.Db.AgentRuns.Count(r => r.Kind == AgentRunKind.WorkInit));
    }

    [Fact]
    public void EditDuringOpenInitRun_IsRefused()
    {
        using var w = new World();
        var (item, _) = w.StartedInit();

        var result = new WorkItemProjectWorkflow(w.Db, w.Clock).SetWrites(item.Id, w.Web.Id, true);

        Assert.False(result.Ok);
        Assert.Equal("WorkItem Init is running; wait for it to finish.", result.Error);
    }

    [Fact]
    public void RerunInit_OnlyWhileWaiting()
    {
        using var w = new World();
        var (item, run) = w.StartedInit();
        var workflow = new WorkItemWorkflow(w.Db, w.Clock);
        Assert.False(workflow.RerunInit(item.Id).Ok);

        Report(w, run, w.Plan());

        Assert.True(workflow.RerunInit(item.Id).Ok);
        Assert.Null(w.Db.WorkItems.Single(x => x.Id == item.Id).InitPlan);
    }

    [Fact]
    public void FailReport_StampsLastErrorAt()
    {
        using var w = new World();
        var (item, run) = w.StartedInit();

        new AgentRunReporter(w.Db, w.Clock).Fail(run.Id, "No such card.");

        var failed = w.Db.WorkItems.Single(x => x.Id == item.Id);
        Assert.Equal("WorkInit failed: No such card.", failed.LastError);
        Assert.Equal(w.Clock.UtcNow, failed.LastErrorAt);
    }

    [Fact]
    public void CompleteWorkInit_ClearsLastErrorAndTime()
    {
        using var w = new World();
        var (item, run) = w.StartedInit();
        w.Db.WorkItems.Single(x => x.Id == item.Id).SetError("earlier failure", w.Clock.UtcNow);
        w.Db.SaveChanges();

        Assert.True(Report(w, run, w.Plan()).Ok);

        var done = w.Db.WorkItems.Single(x => x.Id == item.Id);
        Assert.Null(done.LastError);
        Assert.Null(done.LastErrorAt);
    }

    [Fact]
    public void RerunInit_ClearsLastErrorAndTime()
    {
        using var w = new World();
        var (item, run) = w.StartedInit();
        Report(w, run, w.Plan());
        w.Db.WorkItems.Single(x => x.Id == item.Id).SetError("earlier failure", w.Clock.UtcNow);
        w.Db.SaveChanges();

        Assert.True(new WorkItemWorkflow(w.Db, w.Clock).RerunInit(item.Id).Ok);

        var rerun = w.Db.WorkItems.Single(x => x.Id == item.Id);
        Assert.Null(rerun.LastError);
        Assert.Null(rerun.LastErrorAt);
    }

    [Fact]
    public async Task EditWhileWaiting_ClearsLastErrorAndTime()
    {
        using var w = new World();
        var (item, run) = w.StartedInit();
        Report(w, run, w.Plan());
        w.Launcher.ExitAll();
        w.Git.Dirty.Add(Path.Combine(w.Group.Path, "web"));
        await w.Engine().TickAsync();
        w.Db.WorkItems.Single(x => x.Id == item.Id).SetError("earlier failure", w.Clock.UtcNow);
        w.Db.SaveChanges();

        Assert.True(new WorkItemProjectWorkflow(w.Db, w.Clock).Remove(item.Id, w.Web.Id).Ok);

        var edited = w.Db.WorkItems.Single(x => x.Id == item.Id);
        Assert.Null(edited.LastError);
        Assert.Null(edited.LastErrorAt);
    }

    /// <summary>TEST-066 (WI-151 TASK-066, R14): a link the Init plan adds back reuses the ID it had before its removal.</summary>
    [Fact]
    public void PlannedLinkReusesRemovedLinkId()
    {
        using var w = new World();
        var docs = new Project { Name = "Docs", RemoteRepoUrl = "https://example.test/docs" };
        w.Db.Projects.Add(docs);
        w.Db.Repos.Add(new Repo { Project = docs, RepoGroup = w.Group, FolderName = "docs" });
        w.Db.SaveChanges();
        var workflow = new WorkItemWorkflow(w.Db, w.Clock);
        var item = workflow.Create(new WorkItem { Name = "Login", System = WorkItemSystem.Jira, ExternalId = "PROJ-1", AutomationLevel = AutomationLevel.None });
        var links = new WorkItemProjectWorkflow(w.Db, w.Clock);
        links.Add(item.Id, w.Api.Id, writes: true);
        links.Add(item.Id, docs.Id, writes: false);
        var original = w.Db.WorkItemProjects.Single(l => l.ProjectId == docs.Id).Id;
        Assert.True(links.Remove(item.Id, docs.Id).Ok);
        Assert.True(workflow.MarkReady(item.Id).Ok);
        w.Engine().TickAsync().GetAwaiter().GetResult();
        var run = w.Db.AgentRuns.Single(r => r.Kind == AgentRunKind.WorkInit);

        var plan = w.Plan() with { Projects = [new WorkInitProject(w.Api.Id, true), new WorkInitProject(docs.Id, false)] };
        Assert.True(new AgentRunReporter(w.Db, w.Clock).CompleteWorkInit(run.Id, plan).Ok);

        Assert.Equal(original, w.Db.WorkItemProjects.Single(l => l.ProjectId == docs.Id).Id);
        Assert.Empty(w.Db.RemovedWorkItemProjectLinks.ToList());
    }
}
