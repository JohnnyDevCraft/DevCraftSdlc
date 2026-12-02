using DevCraft.Core.Automation;
using DevCraft.Core.Domain;

namespace DevCraft.Core.Tests;

public class AgentSystemScannerTests
{
    private const string ClaudeHelp = """
        Options:
          --effort <level>                      Effort level for the current session
                                                (low, medium, high, xhigh, max)
          --model <model>                       Model for the current session. Use an
                                                alias for the latest model (e.g.
                                                'fable', 'opus', or 'sonnet') or a
                                                model's full name.
        """;

    [Fact]
    public void ParseHelp_ClaudeHelp_ReadsEffortLevelsAndAliases()
    {
        var (models, levels) = AgentSystemScanner.ParseHelp(ClaudeHelp);

        Assert.Equal(["low", "medium", "high", "xhigh", "max"], levels);
        Assert.Equal(["fable", "opus", "sonnet"], models);
    }

    [Fact]
    public async Task Scan_FindsClaude_AddsSystemModelsAndLevels()
    {
        using var directory = new TestDirectory();
        using var context = directory.CreateContext();
        var shell = new FakeShellRunner();
        shell.Enqueue(0, "/usr/local/bin/claude\n");
        shell.Enqueue(0, "2.1.333 (Claude Code)\n");
        shell.Enqueue(0, ClaudeHelp);
        shell.Enqueue(1, "");

        var result = await new AgentSystemScanner(context, shell).ScanAsync(directory.Path);

        var system = context.AgentSystems.Single();
        Assert.Equal("Claude Code", system.Name);
        Assert.Equal("2.1.333 (Claude Code)", system.Version);
        Assert.Contains("--dangerously-skip-permissions", system.Arguments);
        Assert.Equal(3, context.AgentSystemModels.Count());
        Assert.Equal(5, context.AgentThinkingLevels.Count());
        Assert.Equal(["Claude Code"], result.Found);
        Assert.Equal(["Codex"], result.Missing);
    }

    [Fact]
    public async Task Scan_MissingExecutable_SkipsSystem()
    {
        using var directory = new TestDirectory();
        using var context = directory.CreateContext();
        var shell = new FakeShellRunner();
        shell.Enqueue(1, "");
        shell.Enqueue(1, "");

        var result = await new AgentSystemScanner(context, shell).ScanAsync(directory.Path);

        Assert.Empty(context.AgentSystems);
        Assert.Empty(result.Found);
    }

    [Fact]
    public async Task Scan_HelpWithoutLists_UsesKnownFallback()
    {
        using var directory = new TestDirectory();
        using var context = directory.CreateContext();
        var shell = new FakeShellRunner();
        shell.Enqueue(1, "");
        shell.Enqueue(0, "/usr/local/bin/codex\n");
        shell.Enqueue(0, "codex-cli 1.0.0\n");
        shell.Enqueue(0, "Usage: codex [OPTIONS]\n");

        await new AgentSystemScanner(context, shell).ScanAsync(directory.Path);

        var system = context.AgentSystems.Single();
        Assert.Equal("Codex", system.Name);
        Assert.NotEmpty(context.AgentSystemModels);
        Assert.NotEmpty(context.AgentThinkingLevels);
    }

    [Fact]
    public async Task Rescan_ModelInUse_IsMarkedInactiveNotDeleted()
    {
        using var directory = new TestDirectory();
        using var context = directory.CreateContext();
        var system = new AgentSystem { Name = "Claude Code", Executable = "claude", Arguments = "-p custom" };
        var old = new AgentSystemModel { Name = "retired", Value = "retired", AgentSystem = system };
        var mine = new AgentSystemModel { Name = "my-model", Value = "my-model", AgentSystem = system, AddedByOperator = true };
        context.AgentSystems.Add(system);
        context.AgentSystemModels.AddRange(old, mine);
        context.Agents.Add(new Agent { Name = "A", System = system, Model = old, Status = FeatureStatus.Discovery });
        context.SaveChanges();
        var shell = new FakeShellRunner();
        shell.Enqueue(0, "/usr/local/bin/claude\n");
        shell.Enqueue(0, "2.2.0\n");
        shell.Enqueue(0, ClaudeHelp);
        shell.Enqueue(1, "");

        await new AgentSystemScanner(context, shell).ScanAsync(directory.Path);

        Assert.False(context.AgentSystemModels.Single(m => m.Name == "retired").Active);
        Assert.True(context.AgentSystemModels.Single(m => m.Name == "my-model").Active);
        Assert.True(context.AgentSystemModels.Single(m => m.Name == "opus").Active);
        Assert.Equal("-p custom", context.AgentSystems.Single().Arguments);
        Assert.Equal("2.2.0", context.AgentSystems.Single().Version);
    }

    [Fact]
    public async Task Scan_StoresResolvedPath()
    {
        using var directory = new TestDirectory();
        using var context = directory.CreateContext();
        var shell = new FakeShellRunner();
        shell.Enqueue(0, "/Users/john/.local/bin/claude\n");
        shell.Enqueue(0, "2.1.333 (Claude Code)\n");
        shell.Enqueue(0, ClaudeHelp);
        shell.Enqueue(1, "");

        await new AgentSystemScanner(context, shell).ScanAsync(directory.Path);

        Assert.Equal("/Users/john/.local/bin/claude", context.AgentSystems.Single().ResolvedPath);
    }

    [Fact]
    public async Task Scan_HelpWithoutThinkingFlag_AddsNoFallbackLevels()
    {
        using var directory = new TestDirectory();
        using var context = directory.CreateContext();
        var shell = new FakeShellRunner();
        shell.Enqueue(0, "/usr/local/bin/claude\n");
        shell.Enqueue(0, "1.0.0 (Claude Code)\n");
        shell.Enqueue(0, "Options:\n  --model <model>  Model for the session\n");
        shell.Enqueue(1, "");

        await new AgentSystemScanner(context, shell).ScanAsync(directory.Path);

        Assert.Empty(context.AgentThinkingLevels.Where(t => t.Active));
    }

    [Fact]
    public async Task Scan_HelpUnreadable_KeepsFallbackLevels()
    {
        using var directory = new TestDirectory();
        using var context = directory.CreateContext();
        var shell = new FakeShellRunner();
        shell.Enqueue(0, "/usr/local/bin/claude\n");
        shell.Enqueue(0, "1.0.0 (Claude Code)\n");
        shell.Enqueue(1, "");
        shell.Enqueue(1, "");

        await new AgentSystemScanner(context, shell).ScanAsync(directory.Path);

        Assert.Equal(5, context.AgentThinkingLevels.Count(t => t.Active));
    }
}
