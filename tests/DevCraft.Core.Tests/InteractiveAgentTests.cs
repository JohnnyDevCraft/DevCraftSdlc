using DevCraft.Core.Automation;
using DevCraft.Core.Domain;

namespace DevCraft.Core.Tests;

internal sealed class FakeTerminalOpener : ITerminalOpener
{
    public List<string> Opened { get; } = [];

    /// <summary>What the window's script would do: write its process ID.</summary>
    public Action<string>? OnOpen { get; set; }

    public TerminalLaunch Open(string scriptFile, string workingDirectory)
    {
        Opened.Add(scriptFile);
        OnOpen?.Invoke(scriptFile);
        return new TerminalLaunch("fake-terminal", ["--", "/bin/sh", scriptFile]);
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

    [Fact]
    public void Start_InteractiveWindowNeverStarts_MessageSaysTheTerminalCouldNotBeOpened()
    {
        using var directory = new TestDirectory();
        var launcher = new ShellAgentLauncher(new OperatorShell("/bin/zsh", windows: false), new FakeTerminalOpener(), TimeSpan.FromMilliseconds(200));

        var error = Assert.Throws<InvalidOperationException>(() => launcher.Start(Launch(directory)));

        Assert.StartsWith("The interactive terminal could not be opened:", error.Message);
        Assert.Contains("fake-terminal", error.Message);
    }

    /// <summary>An agent "executable" that leaves a marker file if anything ever runs it.</summary>
    private static AgentLaunch MarkerLaunch(TestDirectory directory, bool interactive)
    {
        var marker = directory.File("ran");
        var agent = directory.File("agent.sh");
        File.WriteAllText(agent, $"#!/bin/sh\ntouch '{marker}'\n");
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(agent, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
        File.WriteAllText(directory.File("prompt.md"), "p");
        Directory.CreateDirectory(directory.File("repo"));
        return new AgentLaunch(
            Guid.NewGuid(),
            new AgentSystem { Name = "Marker", Executable = agent, InteractiveArguments = "--go" },
            "",
            null,
            directory.File("repo"),
            directory.File("prompt.md"),
            directory.File("run.log"),
            interactive);
    }

    [Fact]
    public void Start_InteractiveOpenThrows_ThrowsAndStartsNoHeadlessProcess()
    {
        if (OperatingSystem.IsWindows())
        {
            return; // The marker agent is a POSIX shell script.
        }

        using var directory = new TestDirectory();
        var opener = new FakeTerminalOpener { OnOpen = _ => throw new InvalidOperationException("no display") };
        var launcher = new ShellAgentLauncher(new OperatorShell("/bin/sh", windows: false), opener, TimeSpan.FromMilliseconds(200));

        Assert.Throws<InvalidOperationException>(() => launcher.Start(MarkerLaunch(directory, interactive: true)));

        Thread.Sleep(500);
        Assert.False(File.Exists(directory.File("ran")));
    }

    [Fact]
    public async Task Start_Unattended_NeverOpensATerminal()
    {
        if (OperatingSystem.IsWindows())
        {
            return; // The marker agent is a POSIX shell script.
        }

        using var directory = new TestDirectory();
        var opener = new FakeTerminalOpener();
        var launcher = new ShellAgentLauncher(new OperatorShell("/bin/sh", windows: false), opener);
        var exited = new TaskCompletionSource();
        launcher.Exited += _ => exited.TrySetResult();

        launcher.Start(MarkerLaunch(directory, interactive: false));
        await exited.Task.WaitAsync(TimeSpan.FromSeconds(20));

        Assert.Empty(opener.Opened);
        Assert.True(File.Exists(directory.File("ran")));
    }

    [Fact]
    public void Start_InteractiveSuccess_LogsTheTerminalCommand()
    {
        using var directory = new TestDirectory();
        var log = new RecordingServiceLog();
        var opener = new FakeTerminalOpener
        {
            OnOpen = script => File.WriteAllText(Path.ChangeExtension(script, ".pid"), Environment.ProcessId.ToString()),
        };
        var launcher = new ShellAgentLauncher(new OperatorShell("/bin/zsh", windows: false), opener, log: log);

        launcher.Start(Launch(directory));

        var script = opener.Opened.Single();
        var entry = Assert.Single(log.Entries, e => e.Level == Microsoft.Extensions.Logging.LogLevel.Information && e.Action == "interactive");
        Assert.Contains($"fake-terminal -- /bin/sh {script}", entry.Message);
    }

    [Fact]
    public void Start_InteractiveOpenFails_LogsErrorWithTerminalCommandAndReason()
    {
        using var directory = new TestDirectory();
        var log = new RecordingServiceLog();
        var opener = new ProcessTerminalOpener(
            new OperatorShell("/bin/sh", windows: false),
            log: log,
            platform: TerminalPlatform.Linux,
            probe: new TerminalProbe(name => name == "gnome-terminal", _ => false, "/home/me", null),
            start: (_, _, _) => throw new InvalidOperationException("gnome-terminal could not open a console window (exit 1)."));
        var launcher = new ShellAgentLauncher(new OperatorShell("/bin/sh", windows: false), opener, TimeSpan.FromMilliseconds(200), log);

        var error = Assert.Throws<InvalidOperationException>(() => launcher.Start(Launch(directory)));

        Assert.StartsWith("The interactive terminal could not be opened:", error.Message);
        var entry = Assert.Single(log.Entries, e => e.Level == Microsoft.Extensions.Logging.LogLevel.Error);
        Assert.Contains("gnome-terminal -- /bin/sh ", entry.Message);
        Assert.Contains("exit 1", entry.Message);
        Assert.DoesNotContain("token", entry.Message, StringComparison.OrdinalIgnoreCase);
    }
}

public class ProcessTerminalOpenerTests
{
    private static TerminalProbe Probe(params string[] onPath) => new(onPath.Contains, _ => false, "/home/me", null);

    [Fact]
    public void Open_ReturnsTheLaunchItStarted()
    {
        var started = new List<TerminalLaunch>();
        var opener = new ProcessTerminalOpener(new OperatorShell("/bin/sh", windows: false), platform: TerminalPlatform.Linux,
            probe: Probe("gnome-terminal"), start: (_, launch, _) => started.Add(launch));

        var launch = opener.Open("/runs/a.sh", "/repo");

        Assert.Equal("gnome-terminal", launch.File);
        Assert.Equal(["--", "/bin/sh", "/runs/a.sh"], launch.Arguments);
        Assert.Same(launch, Assert.Single(started));
    }

    [Fact]
    public void Open_SelectedTerminalFails_FallsBackWithWarningNamingBoth()
    {
        var log = new RecordingServiceLog();
        var opener = new ProcessTerminalOpener(new OperatorShell("/bin/sh", windows: false), () => "kitty", log, TerminalPlatform.Linux,
            Probe("kitty", "gnome-terminal"),
            (_, launch, _) =>
            {
                if (launch.File == "kitty")
                {
                    throw new InvalidOperationException("kitty could not open a console window (exit 1).");
                }
            });

        var launch = opener.Open("/runs/a.sh", "/repo");

        Assert.Equal("gnome-terminal", launch.File);
        var warning = Assert.Single(log.Entries, e => e.Level == Microsoft.Extensions.Logging.LogLevel.Warning);
        Assert.Contains("kitty", warning.Message);
        Assert.Contains("gnome-terminal", warning.Message);
    }

    [Fact]
    public void Open_SelectedTerminalFailsAndNoFallbackResolves_KeepsTheSelectedTerminalsError()
    {
        // kitty is found when it is selected, then no terminal at all is found for the fallback.
        var kittySeen = false;
        var probe = new TerminalProbe(name => name == "kitty" && !kittySeen && (kittySeen = true), _ => false, "/home/me", null);
        var log = new RecordingServiceLog();
        var opener = new ProcessTerminalOpener(new OperatorShell("/bin/sh", windows: false), () => "kitty", log, TerminalPlatform.Linux,
            probe,
            (_, _, _) => throw new InvalidOperationException("kitty could not open a console window (exit 1)."));

        var error = Assert.Throws<InvalidOperationException>(() => opener.Open("/runs/a.sh", "/repo"));

        Assert.StartsWith("The interactive terminal could not be opened:", error.Message);
        Assert.Contains("kitty", error.Message);
        Assert.Contains("exit 1", error.Message);
        var warning = Assert.Single(log.Entries, e => e.Level == Microsoft.Extensions.Logging.LogLevel.Warning);
        Assert.Contains("kitty", warning.Message);
        Assert.Contains("exit 1", warning.Message);
    }

    [Fact]
    public void Open_FallbackAlsoFails_ThrowsNamingTheFallbackCommand()
    {
        var opener = new ProcessTerminalOpener(new OperatorShell("/bin/sh", windows: false), () => "kitty", null, TerminalPlatform.Linux,
            Probe("kitty", "gnome-terminal"),
            (_, launch, _) => throw new InvalidOperationException($"{launch.File} could not open a console window (exit 1)."));

        var error = Assert.Throws<InvalidOperationException>(() => opener.Open("/runs/a.sh", "/repo"));

        Assert.StartsWith("The interactive terminal could not be opened:", error.Message);
        Assert.Contains("gnome-terminal -- /bin/sh /runs/a.sh", error.Message);
    }
}
