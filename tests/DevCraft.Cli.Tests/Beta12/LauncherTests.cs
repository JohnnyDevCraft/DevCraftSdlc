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

    /// <summary>WI-133 R1.5: a CLI conversation is driven by the operator, so its opening message still says so.</summary>
    [Fact]
    public void CliConversation_OpeningMessageSaysOperatorPresent()
    {
        var runner = new FakeInteractiveProcessRunner();
        var launcher = new InteractiveAgentLauncher(runner, new FakeShellRunner((_, _) => new ShellResult(0, "", "")), new FakeConsoleInteraction([]));

        launcher.Launch(new AgentChoice(TestData.System("Claude Code"), "opus", null), "p", Path.GetTempPath());

        Assert.Contains("The operator is watching this session and may answer your questions here", Assert.Single(runner.Runs).CommandLine);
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
    public void PromptFileAndFolderDeletedAfterRun()
    {
        var runner = new FakeInteractiveProcessRunner();

        new InteractiveAgentLauncher(runner, new FakeShellRunner((_, _) => new ShellResult(0, "", "")), new FakeConsoleInteraction([]))
            .Launch(new AgentChoice(TestData.System("Claude Code"), null, null), "delete me", Path.GetTempPath());

        var promptFile = Assert.Single(runner.PromptFiles);
        Assert.Equal("delete me", Assert.Single(runner.Runs).PromptText);
        Assert.False(File.Exists(promptFile));
        Assert.False(Directory.Exists(Path.GetDirectoryName(promptFile)));
    }

    [Fact]
    public void EachRunUsesItsOwnPrivateFolder()
    {
        var runner = new FakeInteractiveProcessRunner();
        UnixFileMode? mode = null;
        runner.OnRun = _ =>
        {
            if (!OperatingSystem.IsWindows())
            {
                mode = File.GetUnixFileMode(Path.GetDirectoryName(runner.PromptFiles[^1])!);
            }
        };
        var launcher = new InteractiveAgentLauncher(runner, new FakeShellRunner((_, _) => new ShellResult(0, "", "")), new FakeConsoleInteraction([]));

        launcher.Launch(new AgentChoice(TestData.System("Claude Code"), null, null), "one", Path.GetTempPath());
        launcher.Launch(new AgentChoice(TestData.System("Claude Code"), null, null), "two", Path.GetTempPath());

        Assert.NotEqual(Path.GetDirectoryName(runner.PromptFiles[0]), Path.GetDirectoryName(runner.PromptFiles[1]));
        Assert.StartsWith("devcraft-", Path.GetFileName(Path.GetDirectoryName(runner.PromptFiles[0])), StringComparison.Ordinal);
        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute, mode);
        }
    }

    [Fact]
    public void MissingInteractiveArgumentsReportedWithoutLaunch()
    {
        var runner = new FakeInteractiveProcessRunner();
        var console = new FakeConsoleInteraction([]);
        var system = TestData.System("Claude Code");
        system.InteractiveArguments = "";

        int exitCode = new InteractiveAgentLauncher(runner, new FakeShellRunner((_, _) => new ShellResult(0, "", "")), console)
            .Launch(new AgentChoice(system, null, null), "p", Path.GetTempPath());

        Assert.Equal(InteractiveAgentLauncher.NotStarted, exitCode);
        Assert.Empty(runner.Runs);
        Assert.Contains(console.StatusMessages, m => m.Contains("has no interactive arguments", StringComparison.Ordinal));
    }

    [Fact]
    public void MissingShellReportedWithoutThrowing()
    {
        var runner = new FakeInteractiveProcessRunner { Throws = new System.ComponentModel.Win32Exception(2, "No such file or directory") };
        var console = new FakeConsoleInteraction([]);

        int exitCode = new InteractiveAgentLauncher(runner, new FakeShellRunner((_, _) => new ShellResult(0, "", "")), console)
            .Launch(new AgentChoice(TestData.System("Claude Code"), null, null), "p", Path.GetTempPath());

        Assert.Equal(InteractiveAgentLauncher.NotStarted, exitCode);
        Assert.Contains(console.StatusMessages, m => m.Contains("Could not start", StringComparison.Ordinal) && m.Contains("No such file or directory", StringComparison.Ordinal));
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
    public void TimeoutReportedAndWritesNothing()
    {
        var shell = new HangingShellRunner();

        var result = new HeadlessAgentRunner(shell, new FakeGitRunner(), TimeSpan.FromMilliseconds(50)).Run(Choice, "p", Path.GetTempPath());

        Assert.False(result.Ok);
        Assert.Null(result.Json);
        Assert.True(shell.Cancelled);
        Assert.Contains("did not finish within", result.Error);
    }

    [Fact]
    public void CallerCancellationStopsTheAgent()
    {
        var shell = new HangingShellRunner();
        using var cancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));

        var result = new HeadlessAgentRunner(shell, new FakeGitRunner()).Run(Choice, "p", Path.GetTempPath(), cancel.Token);

        Assert.False(result.Ok);
        Assert.True(shell.Cancelled);
        Assert.Contains("cancelled", result.Error);
    }

    [Fact]
    public void PromptFolderIsPrivateAndDeleted()
    {
        string? promptFile = null;
        UnixFileMode? mode = null;
        var shell = new FakeShellRunner((command, _) =>
        {
            promptFile = FakeShellRunner.PromptFile(command);
            if (!OperatingSystem.IsWindows())
            {
                mode = File.GetUnixFileMode(Path.GetDirectoryName(promptFile)!);
            }

            return new ShellResult(0, "{}", "");
        });

        new HeadlessAgentRunner(shell, new FakeGitRunner()).Run(Choice, "p", Path.GetTempPath());

        Assert.NotNull(promptFile);
        Assert.StartsWith("devcraft-", Path.GetFileName(Path.GetDirectoryName(promptFile)), StringComparison.Ordinal);
        Assert.False(Directory.Exists(Path.GetDirectoryName(promptFile)));
        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute, mode);
        }
    }

    [Fact]
    public void MissingGitStillRunsTheAgent()
    {
        var shell = new FakeShellRunner((_, _) => new ShellResult(0, "{\"ok\":true}", ""));

        var result = new HeadlessAgentRunner(shell, new ThrowingGitRunner()).Run(Choice, "p", Path.GetTempPath());

        Assert.True(result.Ok, result.Error);
        Assert.Empty(result.ChangedPaths);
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
