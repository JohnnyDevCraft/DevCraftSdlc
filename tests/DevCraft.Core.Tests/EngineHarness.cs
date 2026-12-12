using DevCraft.Core.Automation;
using DevCraft.Core.Data;
using DevCraft.Core.Domain;

namespace DevCraft.Core.Tests;

/// <summary>An engine over a temporary database with the fake launcher (which is also the session control) and a fake clock.</summary>
internal sealed class EngineHarness : IDisposable
{
    public EngineHarness(int maxAgents = 2)
    {
        Context = Directory.CreateContext();
        Options = new AutomationOptions
        {
            DataFolder = Directory.Path,
            MaxConcurrentAgents = maxAgents,
            AgentTimeout = TimeSpan.FromMinutes(60),
            ApiBaseUrl = "http://127.0.0.1:5517",
            ApiToken = "token",
        };
        Options.Pause = by => Clock.Advance(by);
        System = new AgentSystem { Name = "Claude Code", Executable = "claude", Arguments = "-p", ModelArg = "--model", ThinkingLevelArg = "--effort" };
        Model = new AgentSystemModel { Name = "opus", Value = "opus", AgentSystem = System };
        Context.AgentSystems.Add(System);
        Context.SaveChanges();
        Group = new RepoGroup { Name = "A", Path = Path.Combine(Directory.Path, "groupA"), SortOrder = 1 };
        Context.RepoGroups.Add(Group);
        Context.SaveChanges();
    }

    public TestDirectory Directory { get; } = new();
    public DevCraftDbContext Context { get; }
    public AutomationOptions Options { get; }
    public FakeClock Clock { get; } = new();
    public FakeAgentLauncher Launcher { get; } = new();
    public FakeGitInspector Git { get; } = new();
    public FakeShellRunner Shell { get; } = new();
    public RecordingServiceLog Log { get; } = new();
    public AgentSystem System { get; }
    public AgentSystemModel Model { get; }
    public RepoGroup Group { get; }

    /// <summary>Remote-backed by default; real-Git tests set a <see cref="Core.Git.LocalGit"/>.</summary>
    public Core.Git.ILocalGit LocalGit { get; set; } = new FakeLocalGit();

    public AutomationEngine Engine() =>
        new(Context, Options, Clock, Launcher, Launcher, Git, new PullRequestService(Shell), new AgentPromptBuilder(Options), Log, LocalGit, Switch, Folders, Validations);

    /// <summary>The automatic merge master switch; on, because each Project's own switch is off.</summary>
    public AutoMerge.TestSwitch Switch { get; } = new() { Enabled = true };

    public IValidationCommands? Validations { get; set; }

    public ReviewFolders Folders { get; } = new();

    /// <summary>The poll step over this harness, with <see cref="Shell"/> as <c>gh</c>.</summary>
    public PullRequestStep Step(IEngineGate? gate = null) => new(gate ?? new AutoMerge.HarnessGate(this), new PullRequestMonitor(Shell, Directory.Path), new PullRequestMerger(Shell, Directory.Path), Git, Log);

    /// <summary>Makes a Feature's pull request read and its review copy ready, as the poll step does.</summary>
    public async Task PollAsync(Feature feature, string branch = "feature/x")
    {
        feature.Branch ??= branch;
        Context.SaveChanges();
        Shell.Enqueue(0, new AutoMerge.PullRequestJson { HeadRef = feature.Branch }.ToString());
        await Step().RunAsync();
    }

    public Agent AddAgent(FeatureStatus status, bool gated = false, Project? project = null)
    {
        var agent = new Agent { Name = status + " agent", System = System, Model = Model, Status = status, Gated = gated, Project = project };
        Context.Agents.Add(agent);
        Context.SaveChanges();
        return agent;
    }

    public Repo AddRepo(Project project, RepoGroup group, string folder = "repo")
    {
        var repo = new Repo { Project = project, RepoGroup = group, FolderName = folder };
        Context.Repos.Add(repo);
        Context.SaveChanges();
        return repo;
    }

    public Feature AddFeature(FeatureStatus status, AutomationLevel automation, bool withRepo = true)
    {
        var (project, _, feature) = Seed.Feature(Context, status, automation);
        if (withRepo)
        {
            feature.Repo = AddRepo(project, Group, project.Name);
            Context.SaveChanges();
        }

        return feature;
    }

    public void Dispose()
    {
        Context.Dispose();
        Directory.Dispose();
    }
}
