using DevCraft.Cli.Agents;
using DevCraft.Core.Automation;

namespace DevCraft.Cli.Tests.Beta12;

public sealed class InteractiveAgentLauncherTests
{
    [Fact]
    public void BuildsInteractiveCommandInWorkingDirectory()
    {
        var runner = new FakeInteractiveProcessRunner();
        var console = new FakeConsoleInteraction([]);
        var launcher = new InteractiveAgentLauncher(runner, new FakeShellRunner((_, _) => new ShellResult(0, "", "")), console);
        var directory = Path.GetTempPath();

        launcher.Launch(new AgentChoice(TestData.System("Claude Code"), "opus", "high"), "# Prompt text", directory);

        var run = Assert.Single(runner.Runs);
        Assert.Equal(directory, run.WorkingDirectory);
        Assert.Contains("--interactive", run.CommandLine);
        Assert.Contains("--model 'opus'", run.CommandLine);
        Assert.Contains("--effort 'high'", run.CommandLine);
        Assert.Equal("# Prompt text", run.PromptText);
    }

    [Fact]
    public void ShowsCommandBeforeLaunch()
    {
        var runner = new FakeInteractiveProcessRunner();
        var console = new FakeConsoleInteraction([]);
        var shown = 0;
        runner.OnRun = _ => shown = console.StatusMessages.Count(m => m.StartsWith("Running: ", StringComparison.Ordinal));

        new InteractiveAgentLauncher(runner, new FakeShellRunner((_, _) => new ShellResult(0, "", "")), console)
            .Launch(new AgentChoice(TestData.System("Claude Code"), "opus", null), "p", Path.GetTempPath());

        Assert.Equal(1, shown);
        Assert.DoesNotContain(console.StatusMessages, m => m.Contains("fake-token", StringComparison.Ordinal));
    }

    [Fact]
    public void PromptFileDeletedAfterRun()
    {
        string? promptFile = null;
        var runner = new FakeInteractiveProcessRunner();
        runner.OnRun = _ => promptFile = Directory.GetFiles(InteractiveAgentLauncher.PromptFolder).Single(f => File.ReadAllText(f) == "delete me");

        new InteractiveAgentLauncher(runner, new FakeShellRunner((_, _) => new ShellResult(0, "", "")), new FakeConsoleInteraction([]))
            .Launch(new AgentChoice(TestData.System("Claude Code"), null, null), "delete me", Path.GetTempPath());

        Assert.NotNull(promptFile);
        Assert.False(File.Exists(promptFile));
    }
}

public sealed class HeadlessAgentRunnerTests
{
    private static AgentChoice Choice => new(TestData.System("Claude Code"), "sonnet", null);

    [Fact]
    public void ParsesJson()
    {
        var shell = new FakeShellRunner((_, _) => new ShellResult(0, "Here you go:\n```json\n{\"message\":\"Fix the board\"}\n```", ""));

        var result = new HeadlessAgentRunner(shell, new FakeGitRunner()).Run(Choice, "Write a commit message.", Path.GetTempPath());

        Assert.True(result.Ok, result.Error);
        Assert.Equal("Fix the board", result.Json!.Value.GetProperty("message").GetString());
    }

    [Fact]
    public void InvalidJsonReportsErrorAndWritesNothing()
    {
        var shell = new FakeShellRunner((_, _) => new ShellResult(0, "I could not do that.", ""));

        var result = new HeadlessAgentRunner(shell, new FakeGitRunner()).Run(Choice, "p", Path.GetTempPath());

        Assert.False(result.Ok);
        Assert.Null(result.Json);
        Assert.Contains("JSON", result.Error);
    }

    [Fact]
    public void PromptForbidsFileWrites()
    {
        var shell = new FakeShellRunner((_, _) => new ShellResult(0, "{}", ""));

        new HeadlessAgentRunner(shell, new FakeGitRunner()).Run(Choice, "Infer project details.", Path.GetTempPath());

        var prompt = shell.Commands.Single().Prompt!;
        Assert.Contains("Infer project details.", prompt);
        Assert.Contains("Return JSON only; do not create or modify files.", prompt);
    }

    [Fact]
    public void UnexpectedFileChangesReported()
    {
        var git = new FakeGitRunner()
            .On("rev-parse --is-inside-work-tree", 0, "true")
            .On("rev-parse HEAD", 0, "abc")
            .On("status --porcelain", 0, "")
            .On("status --porcelain", 0, " M README.md\n?? notes.txt\n");
        var shell = new FakeShellRunner((_, _) => new ShellResult(0, "{\"ok\":true}", ""));

        var result = new HeadlessAgentRunner(shell, git).Run(Choice, "p", Path.GetTempPath());

        Assert.True(result.Ok);
        Assert.Equal(["README.md", "notes.txt"], result.ChangedPaths.ToArray());
    }
}
