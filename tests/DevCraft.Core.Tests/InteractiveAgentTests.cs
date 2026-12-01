using DevCraft.Core.Automation;
using DevCraft.Core.Domain;

namespace DevCraft.Core.Tests;

internal sealed class FakeTerminalOpener : ITerminalOpener
{
    public List<string> Opened { get; } = [];

    /// <summary>What the window's script would do: write its process ID.</summary>
    public Action<string>? OnOpen { get; set; }

    public void Open(string scriptFile, string workingDirectory)
    {
        Opened.Add(scriptFile);
        OnOpen?.Invoke(scriptFile);
    }
}

public class InteractiveCommandTests
{
    private static readonly OperatorShell Unix = new("/bin/zsh", windows: false);

    private static AgentSystem Claude() => new()
    {
        Name = "Claude Code",
        Executable = "claude",
        Arguments = "-p --dangerously-skip-permissions",
        InteractiveArguments = "--dangerously-skip-permissions",
        ModelArg = "--model",
        ThinkingLevelArg = "--effort",
    };

    [Fact]
    public void BuildInteractive_UsesInteractiveArgumentsAndPointsAtPromptFile()
    {
        var command = AgentCommandBuilder.BuildInteractive(Claude(), "opus", "high", "/data/prompts/run.md", Unix);

        Assert.StartsWith("claude --dangerously-skip-permissions --model 'opus' --effort 'high' '", command);
        Assert.Contains("/data/prompts/run.md", command);
        Assert.DoesNotContain(" -p ", command);
        Assert.DoesNotContain("<", command);
    }

    [Fact]
    public void BuildInteractive_NoInteractiveArguments_UsesKnownDefaultForExecutable()
    {
        var system = Claude();
        system.InteractiveArguments = "";

        var command = AgentCommandBuilder.BuildInteractive(system, "opus", null, "/p.md", Unix);

        Assert.StartsWith("claude --dangerously-skip-permissions --model 'opus' '", command);
    }

    [Fact]
    public void BuildInteractive_UnknownSystemWithoutInteractiveArguments_Throws()
    {
        var system = new AgentSystem { Name = "Other", Executable = "other", Arguments = "--batch" };

        var error = Assert.Throws<InvalidOperationException>(() => AgentCommandBuilder.BuildInteractive(system, "m", null, "/p.md", Unix));

        Assert.Contains("interactive arguments", error.Message);
    }

    [Fact]
    public void KnownSystems_HaveInteractiveArguments()
    {
        var claude = AgentSystemScanner.KnownSystems.Single(k => k.Executable == "claude");
        var codex = AgentSystemScanner.KnownSystems.Single(k => k.Executable == "codex");

        Assert.Equal("--dangerously-skip-permissions", claude.InteractiveArguments);
        Assert.Equal("--dangerously-bypass-approvals-and-sandbox", codex.InteractiveArguments);
    }

    [Fact]
    public void UnixScript_RecordsPidRunsCommandInOperatorShellAndWritesExitMarker()
    {
        var script = TerminalScripts.Unix(Unix, "claude 'x'", "/work/repo", "/data/runs/a.pid", "/data/runs/a.exit");

        Assert.StartsWith("#!/bin/sh\n", script);
        Assert.Contains("cd '/work/repo' || exit 1", script);
        Assert.Contains("echo $$ > '/data/runs/a.pid'", script);
        Assert.Contains("'/bin/zsh' -l -i -c 'claude '\\''x'\\'''", script);
        Assert.Contains("> '/data/runs/a.exit'", script);
    }

    [Fact]
    public void WindowsScript_RecordsPidRunsCommandWritesExitMarkerAndWaitsForEnter()
    {
        var windows = new OperatorShell("pwsh", windows: true);

        var script = TerminalScripts.Windows(windows, "claude 'x'", @"C:\work\repo", @"C:\data\a.pid", @"C:\data\a.exit");

        Assert.Contains(@"Set-Location -LiteralPath 'C:\work\repo'", script);
        Assert.Contains(@"$PID | Set-Content -LiteralPath 'C:\data\a.pid'", script);
        Assert.Contains("claude 'x'", script);
        Assert.Contains(@"Set-Content -LiteralPath 'C:\data\a.exit'", script);
        Assert.Contains("Read-Host", script);
    }

    [Fact]
    public void TerminalCommand_MacOpensTerminal()
    {
        var (file, arguments) = TerminalCommand.For(TerminalPlatform.MacOS, "/data/a.command", "pwsh", _ => false);

        Assert.Equal("/usr/bin/open", file);
        Assert.Equal(["-a", "Terminal", "/data/a.command"], arguments);
    }

    [Theory]
    [InlineData("gnome-terminal", new[] { "--", "/bin/sh", "/data/a.sh" })]
    [InlineData("x-terminal-emulator", new[] { "-e", "/bin/sh", "/data/a.sh" })]
    [InlineData("xterm", new[] { "-e", "/bin/sh", "/data/a.sh" })]
    public void TerminalCommand_LinuxUsesFirstTerminalFound(string installed, string[] expected)
    {
        var (file, arguments) = TerminalCommand.For(TerminalPlatform.Linux, "/data/a.sh", "pwsh", name => name == installed);

        Assert.Equal(installed, file);
        Assert.Equal(expected, arguments);
    }

    [Fact]
    public void TerminalCommand_LinuxWithoutTerminal_Throws()
    {
        var error = Assert.Throws<InvalidOperationException>(() => TerminalCommand.For(TerminalPlatform.Linux, "/data/a.sh", "pwsh", _ => false));

        Assert.Contains("terminal", error.Message);
    }

    [Fact]
    public void TerminalCommand_WindowsRunsScriptInOperatorPowerShell()
    {
        var (file, arguments) = TerminalCommand.For(TerminalPlatform.Windows, @"C:\data\a.ps1", "pwsh", _ => false);

        Assert.Equal("pwsh", file);
        Assert.Equal(["-NoLogo", "-ExecutionPolicy", "Bypass", "-File", @"C:\data\a.ps1"], arguments);
    }
}

public class InteractiveLauncherTests
{
    private static AgentLaunch Launch(TestDirectory directory) => new(
        Guid.NewGuid(),
        new AgentSystem { Name = "Claude Code", Executable = "claude", InteractiveArguments = "--dangerously-skip-permissions", ModelArg = "--model" },
        "opus",
        null,
        directory.File("repo"),
        directory.File("prompt.md"),
        directory.File("run.log"),
        Interactive: true);

    [Fact]
    public void Start_Interactive_OpensTerminalAndReturnsScriptPid()
    {
        using var directory = new TestDirectory();
        var opener = new FakeTerminalOpener
        {
            OnOpen = script => File.WriteAllText(Path.ChangeExtension(script, ".pid"), Environment.ProcessId.ToString()),
        };
        var launcher = new ShellAgentLauncher(new OperatorShell("/bin/zsh", windows: false), opener);

        var pid = launcher.Start(Launch(directory));

        Assert.Equal(Environment.ProcessId, pid);
        var script = Assert.Single(opener.Opened);
        Assert.Contains("claude --dangerously-skip-permissions", File.ReadAllText(script));
        Assert.True(launcher.IsAlive(pid));
        Assert.Contains("interactive", File.ReadAllText(directory.File("run.log")));
    }

    [Fact]
    public void IsAlive_InteractiveExitMarkerWritten_IsFalse()
    {
        using var directory = new TestDirectory();
        var opener = new FakeTerminalOpener
        {
            OnOpen = script => File.WriteAllText(Path.ChangeExtension(script, ".pid"), Environment.ProcessId.ToString()),
        };
        var launcher = new ShellAgentLauncher(new OperatorShell("/bin/zsh", windows: false), opener);
        var pid = launcher.Start(Launch(directory));

        File.WriteAllText(Path.ChangeExtension(opener.Opened.Single(), ".exit"), "0");

        Assert.False(launcher.IsAlive(pid));
    }

    [Fact]
    public void Start_InteractiveWindowNeverStarts_Throws()
    {
        using var directory = new TestDirectory();
        var launcher = new ShellAgentLauncher(new OperatorShell("/bin/zsh", windows: false), new FakeTerminalOpener(), TimeSpan.FromMilliseconds(200));

        var error = Assert.Throws<InvalidOperationException>(() => launcher.Start(Launch(directory)));

        Assert.Contains("window", error.Message);
    }
}
