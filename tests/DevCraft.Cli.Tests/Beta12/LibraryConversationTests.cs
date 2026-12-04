using System.Net.Http.Json;
using System.Text.Json.Nodes;
using DevCraft.Cli.Agents;
using DevCraft.Cli.Library;
using DevCraft.Core.Automation;
using DevCraft.Core.Library;
using DevCraft.Service.Tests;

namespace DevCraft.Cli.Tests.Beta12;

/// <summary>TEST-042: Run Skill runs the skill text the service has now, as the UI last saved it (TASK-064, R6.3).</summary>
[Collection("Service")]
public sealed class RunSkillTests(ServiceFactory factory) : IClassFixture<ServiceFactory>
{
    [Fact]
    public async Task UsesCurrentDatabaseContent()
    {
        using var harness = new CliIntegrationHarness(factory);
        LibraryIntegration.SeedAgentSystem(factory);
        var api = factory.Authorized();
        var name = "Run Me " + Guid.NewGuid().ToString("N")[..6];
        var created = await (await api.PostAsJsonAsync("/api/library/skills", new { name, content = "# First text" })).Content.ReadFromJsonAsync<JsonObject>();
        var id = created!["id"]!.GetValue<Guid>();
        // Edited through the API, as the UI would, after the CLI could have cached the list.
        (await api.PutAsJsonAsync($"/api/library/skills/{id}", new { name, content = "# Edited in the UI" })).EnsureSuccessStatusCode();
        var runner = new FakeInteractiveProcessRunner();
        var console = new FakeConsoleInteraction([], LibraryIntegration.AgentAnswers);
        var session = harness.Session(console);

        new RunSkill(session, new LibraryConversation(session, runner, new FakeShellRunner((_, _) => new ShellResult(0, "", "")))).Run(id);

        var run = Assert.Single(runner.Runs);
        Assert.Contains("# Edited in the UI", run.PromptText);
        Assert.DoesNotContain("# First text", run.PromptText);
        Assert.Equal(harness.LaunchDirectory, run.WorkingDirectory);
        Assert.False(File.Exists(Assert.Single(runner.PromptFiles)));
    }

    [Fact]
    public async Task NonZeroExitCodeReported()
    {
        using var harness = new CliIntegrationHarness(factory);
        LibraryIntegration.SeedAgentSystem(factory);
        var name = "Exit Code " + Guid.NewGuid().ToString("N")[..6];
        var created = await (await factory.Authorized().PostAsJsonAsync("/api/library/skills", new { name, content = "# Text" })).Content.ReadFromJsonAsync<JsonObject>();
        var runner = new FakeInteractiveProcessRunner { ExitCode = 2 };
        var console = new FakeConsoleInteraction([], LibraryIntegration.AgentAnswers);
        var session = harness.Session(console);

        new RunSkill(session, new LibraryConversation(session, runner, new FakeShellRunner((_, _) => new ShellResult(0, "", "")))).Run(created!["id"]!.GetValue<Guid>());

        Assert.Contains($"{LibraryIntegration.SystemName} exited with code 2.", console.StatusMessages);
    }
}

/// <summary>TEST-043: Create Skill and its siblings save to the database through the API, not to profile files (TASK-065).</summary>
[Collection("Service")]
public sealed class CreateLibraryItemTests(ServiceFactory factory) : IClassFixture<ServiceFactory>
{
    [Theory]
    [InlineData("Create Skill", "skills")]
    [InlineData("Create Standard", "standards")]
    [InlineData("Create Architecture", "architectures")]
    [InlineData("Create Project Type", "templates")]
    public async Task SavesToDatabaseNotProfile(string action, string route)
    {
        using var harness = new CliIntegrationHarness(factory);
        LibraryIntegration.SeedAgentSystem(factory);
        var profile = V1LibraryImporter.DefaultProfileFolder();
        var profileBefore = LibraryIntegration.Snapshot(profile);
        var harnessBefore = harness.Files();
        var name = "Authored " + Guid.NewGuid().ToString("N")[..6];
        var runner = new FakeInteractiveProcessRunner();
        // The "agent": writes the finished document where the prompt says.
        runner.OnRun = _ => File.WriteAllText(LibraryIntegration.OutputFile(runner.Runs[^1].PromptText!), "# " + name + "\n\nWritten in conversation.");
        var console = new FakeConsoleInteraction([], [action, .. LibraryIntegration.AgentAnswers, "Back"]);
        console.EnqueueFieldEdit(new Dictionary<string, string> { ["name"] = name });

        new LibraryMenu(runner, new FakeShellRunner((_, _) => new ShellResult(0, "", ""))).Run(harness.Session(console));

        var items = await factory.Authorized().GetFromJsonAsync<JsonArray>($"/api/library/{route}");
        var saved = items!.Single(i => i!["name"]!.GetValue<string>() == name)!;
        Assert.Contains("Written in conversation.", saved["content"]!.GetValue<string>());
        Assert.Equal(profileBefore, LibraryIntegration.Snapshot(profile));
        Assert.Equal(harnessBefore, harness.Files());
        Assert.Contains(console.StatusMessages, m => m.StartsWith($"Saved {name}", StringComparison.Ordinal));
    }

    [Fact]
    public void OutputFolderIsPrivateAndDeleted()
    {
        using var harness = new CliIntegrationHarness(factory);
        LibraryIntegration.SeedAgentSystem(factory);
        var runner = new FakeInteractiveProcessRunner();
        string? output = null;
        UnixFileMode? mode = null;
        runner.OnRun = _ =>
        {
            output = LibraryIntegration.OutputFile(runner.Runs[^1].PromptText!);
            if (!OperatingSystem.IsWindows())
            {
                mode = File.GetUnixFileMode(Path.GetDirectoryName(output)!);
            }
        };
        var console = new FakeConsoleInteraction([], ["Create Skill", .. LibraryIntegration.AgentAnswers, "Back"]);
        console.EnqueueFieldEdit(new Dictionary<string, string> { ["name"] = "Private " + Guid.NewGuid().ToString("N")[..6] });

        new LibraryMenu(runner, new FakeShellRunner((_, _) => new ShellResult(0, "", ""))).Run(harness.Session(console));

        Assert.NotNull(output);
        Assert.StartsWith("devcraft-", Path.GetFileName(Path.GetDirectoryName(output)), StringComparison.Ordinal);
        Assert.False(Directory.Exists(Path.GetDirectoryName(output)));
        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute, mode);
        }
    }

    [Fact]
    public void NoDocumentSavesNothing()
    {
        using var harness = new CliIntegrationHarness(factory);
        LibraryIntegration.SeedAgentSystem(factory);
        var console = new FakeConsoleInteraction([], ["Create Skill", .. LibraryIntegration.AgentAnswers, "Back"]);
        console.EnqueueFieldEdit(new Dictionary<string, string> { ["name"] = "Never written" });

        new LibraryMenu(new FakeInteractiveProcessRunner(), new FakeShellRunner((_, _) => new ShellResult(0, "", ""))).Run(harness.Session(console));

        Assert.Contains(console.StatusMessages, m => m.Contains("nothing was saved", StringComparison.Ordinal));
        Assert.False(factory.WithDb(db => db.Skills.Any(s => s.Name == "Never written")));
    }
}

internal static class LibraryIntegration
{
    public const string SystemName = "AAA Library Agent";

    /// <summary>The answers that pick the seeded system (first by name), its first model and the system default level.</summary>
    public static readonly string[] AgentAnswers = [SystemName, "sonnet", AgentSelectionPrompt.DefaultLevel];

    public static void SeedAgentSystem(ServiceFactory factory) => factory.WithDb(db =>
    {
        if (!db.AgentSystems.Any(s => s.Name == SystemName))
        {
            db.AgentSystems.Add(TestData.System(SystemName));
            db.SaveChanges();
        }

        return true;
    });

    /// <summary>The output file named in an authoring prompt (the line after "to this file and nowhere else:").</summary>
    public static string OutputFile(string prompt)
    {
        var lines = prompt.Split('\n').Select(l => l.Trim()).ToList();
        return lines[lines.FindIndex(l => l.EndsWith("to this file and nowhere else:", StringComparison.Ordinal)) + 1];
    }

    public static List<string> Snapshot(string folder) => Directory.Exists(folder)
        ? Directory.GetFiles(folder, "*", SearchOption.AllDirectories).Select(f => $"{f}|{File.GetLastWriteTimeUtc(f):O}|{new FileInfo(f).Length}").Order().ToList()
        : [];
}
