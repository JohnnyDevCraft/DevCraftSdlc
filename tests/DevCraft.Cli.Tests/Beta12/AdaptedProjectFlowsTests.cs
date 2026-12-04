using System.Text.Json.Nodes;
using DevCraft.Cli.Agents;
using DevCraft.Cli.Navigation;
using DevCraft.Cli.Projects;
using DevCraft.Core.Automation;
using DevCraft.Core.Configuration;
using DevCraft.Core.Domain;

namespace DevCraft.Cli.Tests.Beta12;

/// <summary>
/// TEST-037: the adapted project flows write Project fields through the API (R4.11, R4.12, AN-10): interactive
/// sessions hand fields back through a temp folder, headless runs map their JSON with the Research Topic 10 mapping.
/// </summary>
public sealed class AdaptedProjectFlowsTests : IDisposable
{
    private static readonly AgentSystem Claude = new() { Name = "Claude Code", Executable = "claude", Active = true, Arguments = "-p", InteractiveArguments = "" };

    private readonly Guid _projectId = Guid.NewGuid();
    private readonly string _root;
    private readonly string _checkout;
    private readonly FakeInteractiveProcessRunner _runner = new();
    private string _shellReply = "{}";

    public AdaptedProjectFlowsTests()
    {
        _root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "devcraft-flows-" + Guid.NewGuid().ToString("N"))).FullName;
        _checkout = Directory.CreateDirectory(Path.Combine(_root, "alpha")).FullName;
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private JsonObject Project() => new()
    {
        ["id"] = _projectId, ["name"] = "Alpha", ["remoteRepoUrl"] = "", ["description"] = "Old description.",
        ["architecture"] = "arch v1", ["discovery"] = "discovery v1", ["theme"] = "theme v1", ["design"] = "design v1",
        ["standards"] = "# Standards\n\nUse tabs.", ["model"] = "model v1", ["governance"] = "gov v1",
    };

    private FakeApi Api()
    {
        var group = new RepoGroup { Name = "Work", Path = _root };
        var config = new AppConfig { BuiltInAgents = new BuiltInAgentSettings { System = "Claude Code" } };
        return new FakeApi()
            .On("GET", "/api/projects", new[] { Project() })
            .On("GET", $"/api/projects/{_projectId}", Project())
            .On("PUT", $"/api/projects/{_projectId}", Project())
            .On("POST", "/api/projects", Project())
            .On("GET", "/api/repos", new[] { new Repo { FolderName = "alpha", ProjectId = _projectId, RepoGroupId = group.Id } })
            .On("GET", "/api/repo-groups", new[] { group })
            .On("GET", "/api/agent-systems", new[] { Claude })
            .On("GET", "/api/settings", config);
    }

    private ProjectFlowsFactory Flows(FakeConsoleInteraction console) => new((_, _) => new ProjectAgentTools(
        new InteractiveAgentLauncher(_runner, new FakeShellRunner((_, _) => new ShellResult(0, "", "")), console),
        new HeadlessAgentRunner(new FakeShellRunner((_, _) => new ShellResult(0, _shellReply, "")), new FakeGitRunner())));

    private void RunAction(FakeApi api, FakeConsoleInteraction console, string action)
    {
        console.EnqueueNavigation(NavigationIntent.Open, _projectId.ToString());
        new ProjectsMenu(CliSessions.Create(api, console), Flows(console)).Run();
    }

    private static JsonNode? Put(FakeApi api) => api.Sent("PUT", "/api/projects/").Select(r => JsonNode.Parse(r.Body!)).SingleOrDefault();

    private static string HandbackFolder(string prompt)
    {
        var line = prompt.Split('\n').First(l => l.StartsWith("Hand-back folder: ", StringComparison.Ordinal));
        return line["Hand-back folder: ".Length..].Trim();
    }

    [Fact]
    public void InteractiveFlowUsesProjectContext()
    {
        var api = Api();
        var console = new FakeConsoleInteraction([], [ProjectAgentFlows.Discovery, "Claude Code"]);

        RunAction(api, console, ProjectAgentFlows.Discovery);

        var run = Assert.Single(_runner.Runs);
        Assert.Equal(_checkout, run.WorkingDirectory);
        Assert.Contains("Project: Alpha", run.PromptText);
        Assert.Contains("project discovery", run.PromptText);
        foreach (var file in new[] { "DESCRIPTION.md", "ARCH.md", "DISCOVERY.md", "THEME.md", "DESIGN.md", "STANDARDS.md", "MODEL.md", "GOV.md" })
        {
            Assert.Contains(file, run.PromptText);
        }

        Assert.Contains("Edit only the files in the hand-back folder", run.PromptText);
        Assert.Null(Put(api));
        Assert.Contains("The agent changed no project fields; nothing was saved.", console.StatusMessages);
    }

    [Fact]
    public void InteractiveHandbackWritesOnlyConfirmedChangedFields()
    {
        var api = Api();
        var console = new FakeConsoleInteraction([], [ProjectAgentFlows.Design, "Claude Code"]);
        console.EnqueueSelectMany("Design");
        _runner.OnRun = _ =>
        {
            var folder = HandbackFolder(_runner.Runs[^1].PromptText!);
            Assert.Equal("design v1", File.ReadAllText(Path.Combine(folder, "DESIGN.md")));
            File.WriteAllText(Path.Combine(folder, "DESIGN.md"), "design v2");
            File.WriteAllText(Path.Combine(folder, "THEME.md"), "theme v2");
        };

        RunAction(api, console, ProjectAgentFlows.Design);

        Assert.Equal(["Theme", "Design"], console.SelectManyChoices.Single().ToArray());
        var saved = Put(api)!;
        Assert.Equal("design v2", saved["design"]!.GetValue<string>());
        Assert.Equal("theme v1", saved["theme"]!.GetValue<string>());
        Assert.Equal("arch v1", saved["architecture"]!.GetValue<string>());
        Assert.False(Directory.Exists(Path.Combine(_checkout, ".devcraft")));
    }

    [Fact]
    public void HandbackFolderDeletedAfterRun()
    {
        var api = Api();
        var console = new FakeConsoleInteraction([], [ProjectAgentFlows.Theme, "Claude Code"]);
        string? folder = null;
        _runner.OnRun = _ =>
            folder = HandbackFolder(_runner.Runs[^1].PromptText!);

        RunAction(api, console, ProjectAgentFlows.Theme);

        Assert.NotNull(folder);
        Assert.False(Directory.Exists(folder));
    }

    private void WriteConstitution(string text = "# Constitution\n\nAll code is tested.")
    {
        Directory.CreateDirectory(Path.Combine(_checkout, ".specify", "memory"));
        File.WriteAllText(Path.Combine(_checkout, ".specify", "memory", "constitution.md"), text);
    }

    private static string Reply(object files, string? conventions = null) => new JsonObject
    {
        ["success"] = true,
        ["summary"] = "Carried the constitution over.",
        ["files"] = JsonNode.Parse(System.Text.Json.JsonSerializer.Serialize(files)),
        ["projectConventions"] = conventions,
    }.ToJsonString();

    [Fact]
    public void ConstitutionImportMapsFields()
    {
        WriteConstitution();
        var md5 = SpecKitConstitutionRecord.ComputeMd5(SpecKitConstitutionRecord.PathFor(_checkout));
        _shellReply = Reply(new[]
        {
            new { name = "ARCH.md", content = "arch v2" }, new { name = "DISCOVERY.md", content = "discovery v2" },
            new { name = "THEME.md", content = "theme v2" }, new { name = "DESIGN.md", content = "design v2" },
            new { name = "MODEL.md", content = "model v2" }, new { name = "GOV.md", content = "gov v2" },
            new { name = "README.md", content = "# Alpha\n\nAlpha tracks orders for small shops.\nIt runs on the web.\n\n## Goals\n\n- Fast" },
        }, "- Languages: C#\n- Branching: trunk");
        var api = Api();
        var console = new FakeConsoleInteraction([], [ProjectAgentFlows.ImportConstitution]);

        RunAction(api, console, ProjectAgentFlows.ImportConstitution);

        var saved = Put(api)!;
        Assert.Equal("arch v2", saved["architecture"]!.GetValue<string>());
        Assert.Equal("discovery v2", saved["discovery"]!.GetValue<string>());
        Assert.Equal("theme v2", saved["theme"]!.GetValue<string>());
        Assert.Equal("design v2", saved["design"]!.GetValue<string>());
        Assert.Equal("model v2", saved["model"]!.GetValue<string>());
        Assert.Equal("Alpha tracks orders for small shops. It runs on the web.", saved["description"]!.GetValue<string>());
        Assert.Equal("# Standards\n\nUse tabs.\n\n## Project conventions\n\n- Languages: C#\n- Branching: trunk", saved["standards"]!.GetValue<string>());
        var governance = saved["governance"]!.GetValue<string>();
        Assert.StartsWith("gov v2\n\n## SpecKit Constitution", governance);
        Assert.Contains(SpecKitConstitutionRecord.RelativePath, governance);
        Assert.Contains(md5, governance);
        Assert.False(Directory.Exists(Path.Combine(_checkout, ".devcraft")));
    }

    [Fact]
    public void AgentWorkflowStateReportedNotStored()
    {
        WriteConstitution();
        _shellReply = Reply(new[] { new { name = "AGENT.md", content = "Project Status: Implementation\nWorking agreement: be kind" } }, "- Tools: dotnet");
        var api = Api();
        var console = new FakeConsoleInteraction([], [ProjectAgentFlows.ImportConstitution]);

        RunAction(api, console, ProjectAgentFlows.ImportConstitution);

        var saved = Put(api)!;
        Assert.DoesNotContain(saved.AsObject(), pair => pair.Value is JsonValue v && v.TryGetValue(out string? s) && s.Contains("Project Status", StringComparison.Ordinal));
        Assert.Contains(console.StatusMessages, m => m.Contains("AGENT.md workflow state and working agreements were not imported", StringComparison.Ordinal));
    }

    [Fact]
    public void InferDetailsWritesOnlyChangedFields()
    {
        _shellReply = Reply(new[] { new { name = "ARCH.md", content = "arch v2" }, new { name = "DISCOVERY.md", content = "discovery v1" } });
        var api = Api();
        var console = new FakeConsoleInteraction([], [ProjectAgentFlows.InferDetails]);

        RunAction(api, console, ProjectAgentFlows.InferDetails);

        var saved = Put(api)!;
        Assert.Equal("arch v2", saved["architecture"]!.GetValue<string>());
        Assert.Contains(console.StatusMessages, m => m.Contains("Updated Architecture.", StringComparison.Ordinal));
        Assert.DoesNotContain(console.StatusMessages, m => m.Contains("Updated Architecture, Discovery", StringComparison.Ordinal));
    }

    [Fact]
    public void InvalidJsonWritesNothing()
    {
        _shellReply = "I could not read the repository.";
        var api = Api();
        var console = new FakeConsoleInteraction([], [ProjectAgentFlows.InferDetails]);

        RunAction(api, console, ProjectAgentFlows.InferDetails);

        Assert.Null(Put(api));
        Assert.Contains(console.StatusMessages, m => m.Contains("did not return valid JSON", StringComparison.Ordinal));
    }

    [Fact]
    public void CreateProjectListsTemplatesAndCreatesRecord()
    {
        var target = Path.Combine(_root, "new-app");
        var api = Api().On("GET", "/api/library/templates", new[]
        {
            new ProjectTemplate { Name = "Web API", Content = "Use ASP.NET Core minimal APIs." },
            new ProjectTemplate { Name = "Console", Content = "A console app." },
        });
        var console = new FakeConsoleInteraction([], ["Web API", "Claude Code"]);
        console.EnqueueFieldEdit(new Dictionary<string, string> { ["name"] = "Orders", ["remoteRepoUrl"] = "", ["description"] = "Order tracking.", ["folder"] = target });
        console.EnqueueSelectMany("Architecture");
        _runner.OnRun = _ =>
        {
            var folder = HandbackFolder(_runner.Runs[^1].PromptText!);
            File.WriteAllText(Path.Combine(folder, "ARCH.md"), "Minimal API, SQLite.");
        };

        new CreateProjectFlow(CliSessions.Create(api, console), Flows(console)).Run();

        Assert.Equal(["Web API", "Console", "Back"], console.SelectChoices[0].ToArray());
        var created = JsonNode.Parse(api.Sent("POST", "/api/projects").Single().Body!)!;
        Assert.Equal("Orders", created["name"]!.GetValue<string>());
        var run = Assert.Single(_runner.Runs);
        Assert.Equal(target, run.WorkingDirectory);
        Assert.Contains("Use ASP.NET Core minimal APIs.", run.PromptText);
        Assert.Equal("Minimal API, SQLite.", Put(api)!["architecture"]!.GetValue<string>());
        Assert.False(Directory.Exists(Path.Combine(target, ".devcraft")));
    }

    [Fact]
    public void CreateProjectBadFolderCreatesNoRecord()
    {
        var blocker = Path.Combine(_root, "taken");
        File.WriteAllText(blocker, "a file, not a folder");
        var api = Api().On("GET", "/api/library/templates", new[] { new ProjectTemplate { Name = "Web API", Content = "c" } });
        var console = new FakeConsoleInteraction([], ["Web API", "Claude Code"]);
        console.EnqueueFieldEdit(new Dictionary<string, string> { ["name"] = "Orders", ["remoteRepoUrl"] = "", ["description"] = "", ["folder"] = Path.Combine(blocker, "app") });

        new CreateProjectFlow(CliSessions.Create(api, console), Flows(console)).Run();

        Assert.Empty(api.Sent("POST", "/api/projects"));
        Assert.Empty(_runner.Runs);
        Assert.Contains(console.StatusMessages, m => m.StartsWith("Could not create the folder", StringComparison.Ordinal) && m.EndsWith("No project was created.", StringComparison.Ordinal));
    }

    [Fact]
    public void CreateProjectAsksFolderInTheForm()
    {
        var api = Api().On("GET", "/api/library/templates", new[] { new ProjectTemplate { Name = "Web API", Content = "c" } });
        var console = new FakeConsoleInteraction([], ["Web API", "Claude Code"]);
        console.EnqueueFieldEdit(new Dictionary<string, string> { ["name"] = "Orders", ["remoteRepoUrl"] = "", ["description"] = "", ["folder"] = Path.Combine(_root, "orders") });

        new CreateProjectFlow(CliSessions.Create(api, console), Flows(console)).Run();

        Assert.Contains(console.FieldEditFields.Single(), f => f.Key == "folder" && f.Required);
        Assert.Empty(console.AskPrompts);
    }

    [Fact]
    public void FailedLaunchIsNotReportedAsNoChanges()
    {
        _runner.Throws = new System.ComponentModel.Win32Exception(2, "No such file or directory");
        var api = Api();
        var console = new FakeConsoleInteraction([], [ProjectAgentFlows.Discovery, "Claude Code"]);

        RunAction(api, console, ProjectAgentFlows.Discovery);

        Assert.Contains(console.StatusMessages, m => m.StartsWith("Could not start Claude Code", StringComparison.Ordinal));
        Assert.DoesNotContain("The agent changed no project fields; nothing was saved.", console.StatusMessages);
        Assert.Null(Put(api));
    }

    [Fact]
    public void NonZeroExitCodeReported()
    {
        _runner.ExitCode = 3;
        var api = Api();
        var console = new FakeConsoleInteraction([], [ProjectAgentFlows.Discovery, "Claude Code"]);

        RunAction(api, console, ProjectAgentFlows.Discovery);

        Assert.Contains("Claude Code exited with code 3.", console.StatusMessages);
    }

    [Fact]
    public void HeadlessFailureSaysNothingWrittenOnce()
    {
        _shellReply = "I could not read the repository.";
        var api = Api();
        var console = new FakeConsoleInteraction([], [ProjectAgentFlows.InferDetails]);

        RunAction(api, console, ProjectAgentFlows.InferDetails);

        var failed = Assert.Single(console.StatusMessages, m => m.StartsWith("Infer Project Details failed", StringComparison.Ordinal));
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(failed, "Nothing was written"));
    }

    [Fact]
    public void UnchangedHeadlessReplySaysSoOnce()
    {
        _shellReply = Reply(new[] { new { name = "ARCH.md", content = "arch v1" } });
        var api = Api();
        var console = new FakeConsoleInteraction([], [ProjectAgentFlows.InferDetails]);

        RunAction(api, console, ProjectAgentFlows.InferDetails);

        Assert.Null(Put(api));
        Assert.Contains(console.StatusMessages, m => m.Contains("No project fields changed", StringComparison.Ordinal));
        Assert.DoesNotContain("Nothing changed; nothing was saved.", console.StatusMessages);
    }
}
