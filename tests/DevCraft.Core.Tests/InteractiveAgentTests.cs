using DevCraft.Core.Automation;
using DevCraft.Core.Domain;

namespace DevCraft.Core.Tests;

internal sealed class FakeTerminalOpener : ITerminalOpener
{
    public List<string> Opened { get; } = [];

    public string Id { get; set; } = "gnome-terminal";
    public string? FellBackFrom { get; set; }

    /// <summary>What the window's script would do: write its process ID.</summary>
    public Action<string>? OnOpen { get; set; }

    public TerminalLaunch Open(string scriptFile, string workingDirectory)
    {
        Opened.Add(scriptFile);
        OnOpen?.Invoke(scriptFile);
        return new TerminalLaunch("fake-terminal", ["--", "/bin/sh", scriptFile], Id: Id, FellBackFrom: FellBackFrom);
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
    public void BuildInteractive_ContainsOnlyConfiguredArguments()
    {
        var mcp = new DevCraft.Core.Mcp.McpLaunch("/opt/devcraft/devcraft-service", ["mcp"], "/data/mcp-claude.json");
        var system = Claude();
        system.InteractiveArguments = "--permission-mode acceptEdits";

        var command = AgentCommandBuilder.BuildInteractive(system, "opus", "high", "/data/prompts/run.md", Unix, mcp);

        var expected = string.Join(' ',
            "claude",
            mcp.AgentArguments(system, Unix),
            "--permission-mode acceptEdits",
            "--model 'opus'",
            "--effort 'high'",
            Unix.Quote(AgentCommandBuilder.OpeningMessage("/data/prompts/run.md", operatorPresent: false)));
        Assert.Equal(expected, command);
        Assert.DoesNotContain("--dangerously", command);
    }

    [Fact]
    public void NoTerminalMessage_IsActionable_AndNeverSuggestsFull()
    {
        var noTerminal = Assert.Throws<InvalidOperationException>(() => TerminalCommand.For(TerminalPlatform.Linux, "/d/a.sh", "pwsh", _ => false)).Message;
        var (_, noDisplay) = LinuxDisplay.Resolve(_ => null, () => null);

        foreach (var message in new[] { noTerminal, noDisplay! })
        {
            Assert.DoesNotContain("Full", message);
        }

        Assert.Contains("Install", noTerminal);
        Assert.Contains("Settings", noTerminal);
        Assert.Contains("Ptyxis", noTerminal);
        Assert.Contains("systemctl --user import-environment", noDisplay);
        Assert.Equal("The interactive terminal could not be opened:", ProcessTerminalOpener.CouldNotOpen);
    }

    /// <summary>WI-133 R1.4: a managed run's opening message never says the operator is watching or will answer.</summary>
    [Fact]
    public void OpeningMessage_OperatorPresentFalse_NeverSaysOperatorIsWatching()
    {
        var message = AgentCommandBuilder.OpeningMessage("/data/prompts/run.md", operatorPresent: false);

        Assert.Contains("/data/prompts/run.md", message);
        Assert.DoesNotContain("watching", message);
        Assert.DoesNotContain("may answer", message);
        Assert.Contains("may be unattended", message);
        Assert.Contains("report to DevCraft", message);
    }

    [Fact]
    public void OpeningMessage_OperatorPresentTrue_KeepsTheConversationWording()
    {
        var message = AgentCommandBuilder.OpeningMessage("/p.md", operatorPresent: true);

        Assert.Contains("The operator is watching this session and may answer your questions here", message);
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
    private static readonly DateTime ScriptStarted = new(2026, 12, 5, 10, 0, 0, DateTimeKind.Utc);

    private static AgentLaunch Launch(TestDirectory directory, Guid? runId = null) => new(
        runId ?? Guid.NewGuid(),
        new AgentSystem { Name = "Claude Code", Executable = "claude", InteractiveArguments = "--dangerously-skip-permissions", ModelArg = "--model" },
        "opus",
        null,
        directory.File("repo"),
        directory.File("prompt.md"),
        directory.File("runs/run.log"),
        "DevCraft · Login page · Research");

    /// <summary>A fake window: its script records the given PID, which the fake process table knows.</summary>
    private static (FakeTerminalOpener Opener, FakeProcessTable Table) Window(int pid = 4242, int? session = 4242, bool known = true)
    {
        var table = new FakeProcessTable();
        if (known)
        {
            table.Add(pid, 1, session, ScriptStarted);
        }

        var opener = new FakeTerminalOpener { OnOpen = script => File.WriteAllText(Path.ChangeExtension(script, ".pid"), pid.ToString()) };
        return (opener, table);
    }

    private static ShellAgentLauncher Launcher(FakeTerminalOpener opener, FakeProcessTable table, RecordingServiceLog? log = null, int waitMs = 2000) =>
        new(new OperatorShell("/bin/zsh", windows: false), opener, TimeSpan.FromMilliseconds(waitMs), log, processes: table, platform: TerminalPlatform.Linux);

    [Fact]
    public void Start_AlwaysOpensATerminal()
    {
        using var directory = new TestDirectory();
        var (opener, table) = Window();
        using var launcher = Launcher(opener, table);

        launcher.Start(Launch(directory));
        launcher.Start(Launch(directory));

        Assert.Equal(2, opener.Opened.Count);
    }

    [Fact]
    public void TrackedStart_ReturnsIdentity()
    {
        using var directory = new TestDirectory();
        var (opener, table) = Window(pid: 4242, session: 4242);
        opener.Id = "ptyxis";
        using var launcher = Launcher(opener, table);
        var runId = Guid.NewGuid();

        var identity = launcher.Start(Launch(directory, runId));

        Assert.Equal(runId, identity.RunId);
        Assert.Equal(4242, identity.LeaderPid);
        Assert.Equal(ScriptStarted, identity.LeaderStartedAt);
        Assert.Equal(4242, identity.SessionId);
        Assert.Equal("ptyxis", identity.TerminalId);
        Assert.Null(identity.FellBackFrom);
        var script = Assert.Single(opener.Opened);
        Assert.Equal(runId.ToString("N") + ".sh", Path.GetFileName(script));
        var text = File.ReadAllText(script);
        Assert.Contains("claude --dangerously-skip-permissions", text);
        Assert.Contains($"DEVCRAFT_RUN_ID='{runId}'", text);
        Assert.Contains("Login page · Research", text);
        Assert.Contains("interactive", File.ReadAllText(directory.File("runs/run.log")));
    }

    [Fact]
    public void TrackedStart_TwoRuns_GetDistinctScriptsMarkersAndIdentities()
    {
        using var directory = new TestDirectory();
        var table = new FakeProcessTable();
        table.Add(5001, 1, 5001, ScriptStarted);
        table.Add(5002, 1, 5002, ScriptStarted.AddSeconds(3));
        var next = 5001;
        var opener = new FakeTerminalOpener { OnOpen = script => File.WriteAllText(Path.ChangeExtension(script, ".pid"), (next++).ToString()) };
        using var launcher = Launcher(opener, table);

        var first = launcher.Start(Launch(directory));
        var second = launcher.Start(Launch(directory));

        Assert.NotEqual(first.RunId, second.RunId);
        Assert.NotEqual(first.LeaderPid, second.LeaderPid);
        Assert.NotEqual(first.SessionId, second.SessionId);
        Assert.Equal(2, opener.Opened.Distinct().Count());
        Assert.True(File.Exists(directory.File($"runs/{first.RunId:N}.pid")));
        Assert.True(File.Exists(directory.File($"runs/{second.RunId:N}.pid")));
    }

    [Fact]
    public void TrackedStart_FallbackTerminal_IsReported()
    {
        using var directory = new TestDirectory();
        var (opener, table) = Window();
        opener.Id = "gnome-terminal";
        opener.FellBackFrom = "kitty";
        using var launcher = Launcher(opener, table);

        var identity = launcher.Start(Launch(directory));

        Assert.Equal("gnome-terminal", identity.TerminalId);
        Assert.Equal("kitty", identity.FellBackFrom);
    }

    [Fact]
    public void Start_WindowNeverStarts_WritesAbortAndThrowsCouldNotOpen()
    {
        using var directory = new TestDirectory();
        var table = new FakeProcessTable();
        var opener = new FakeTerminalOpener();
        using var launcher = Launcher(opener, table, waitMs: 200);
        var runId = Guid.NewGuid();

        var error = Assert.Throws<InvalidOperationException>(() => launcher.Start(Launch(directory, runId)));

        Assert.StartsWith(ProcessTerminalOpener.CouldNotOpen, error.Message);
        Assert.Contains("fake-terminal", error.Message);
        Assert.Contains("window", error.Message);
        Assert.True(File.Exists(directory.File($"runs/{runId:N}.abort")));
    }

    [Fact]
    public void Start_IdentityCannotBeRead_WritesAbortAndThrowsCouldNotOpen()
    {
        using var directory = new TestDirectory();
        var (opener, table) = Window(known: false);
        using var launcher = Launcher(opener, table);
        var runId = Guid.NewGuid();

        var error = Assert.Throws<InvalidOperationException>(() => launcher.Start(Launch(directory, runId)));

        Assert.StartsWith(ProcessTerminalOpener.CouldNotOpen, error.Message);
        Assert.True(File.Exists(directory.File($"runs/{runId:N}.abort")));
    }

    [Fact]
    public void Start_NoSessionId_OnUnix_WritesAbort()
    {
        using var directory = new TestDirectory();
        var (opener, table) = Window(session: null);
        using var launcher = Launcher(opener, table);
        var runId = Guid.NewGuid();

        Assert.Throws<InvalidOperationException>(() => launcher.Start(Launch(directory, runId)));

        Assert.True(File.Exists(directory.File($"runs/{runId:N}.abort")));
    }

    [Fact]
    public void Start_OpenThrows_ThrowsAndStartsNoProcess()
    {
        using var directory = new TestDirectory();
        var table = new FakeProcessTable();
        var opener = new FakeTerminalOpener { OnOpen = _ => throw new InvalidOperationException("no display") };
        using var launcher = Launcher(opener, table, waitMs: 200);

        var error = Assert.Throws<InvalidOperationException>(() => launcher.Start(Launch(directory)));

        Assert.StartsWith(ProcessTerminalOpener.CouldNotOpen, error.Message);
        Assert.Contains("no display", error.Message);
        Assert.Empty(table.Signals);
    }

    [Fact]
    public async Task ExitMarker_RaisesExited()
    {
        using var directory = new TestDirectory();
        var (opener, table) = Window();
        using var launcher = Launcher(opener, table);
        var exited = new List<Guid>();
        var raised = new TaskCompletionSource<Guid>();
        launcher.Exited += id =>
        {
            lock (exited)
            {
                exited.Add(id);
            }

            raised.TrySetResult(id);
        };
        var identity = launcher.Start(Launch(directory));

        await File.WriteAllTextAsync(directory.File($"runs/{identity.RunId:N}.exit"), "0");
        var id = await raised.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await File.WriteAllTextAsync(directory.File($"runs/{identity.RunId:N}.exit"), "0\n");
        await Task.Delay(300);

        Assert.Equal(identity.RunId, id);
        lock (exited)
        {
            Assert.Single(exited);
        }
    }

    [Fact]
    public void Start_Unix_RunsFolderAndScriptArePrivateToTheOperator()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        using var directory = new TestDirectory();
        Directory.CreateDirectory(directory.File("runs"));
        File.SetUnixFileMode(directory.File("runs"), (UnixFileMode)0b111_111_101);
        var (opener, table) = Window();
        using var launcher = Launcher(opener, table);

        launcher.Start(Launch(directory));

        var owner = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
        Assert.Equal(owner, File.GetUnixFileMode(directory.File("runs")));
        Assert.Equal(owner, File.GetUnixFileMode(opener.Opened.Single()));
    }

    [Fact]
    public void Start_Success_LogsTheTerminalCommandAndIdentity()
    {
        using var directory = new TestDirectory();
        var log = new RecordingServiceLog();
        var (opener, table) = Window();
        using var launcher = Launcher(opener, table, log);

        launcher.Start(Launch(directory));

        var script = opener.Opened.Single();
        var entry = Assert.Single(log.Entries, e => e.Level == Microsoft.Extensions.Logging.LogLevel.Information && e.Action == "interactive");
        Assert.Contains($"fake-terminal -- /bin/sh {script}", entry.Message);
        Assert.Contains("script PID 4242", entry.Message);
        Assert.DoesNotContain("token", entry.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Start_OpenFails_LogsErrorWithTerminalCommandAndReason()
    {
        using var directory = new TestDirectory();
        var log = new RecordingServiceLog();
        var opener = new ProcessTerminalOpener(
            new OperatorShell("/bin/sh", windows: false),
            log: log,
            platform: TerminalPlatform.Linux,
            probe: new TerminalProbe(name => name == "gnome-terminal", _ => false, "/home/me", null),
            start: (_, _, _) => throw new InvalidOperationException("gnome-terminal could not open a console window (exit 1)."));
        using var launcher = new ShellAgentLauncher(new OperatorShell("/bin/sh", windows: false), opener, TimeSpan.FromMilliseconds(200), log,
            processes: new FakeProcessTable(), platform: TerminalPlatform.Linux);

        var error = Assert.Throws<InvalidOperationException>(() => launcher.Start(Launch(directory)));

        Assert.StartsWith("The interactive terminal could not be opened:", error.Message);
        var entry = Assert.Single(log.Entries, e => e.Level == Microsoft.Extensions.Logging.LogLevel.Error);
        Assert.Contains("gnome-terminal -- /bin/sh ", entry.Message);
        Assert.Contains("exit 1", entry.Message);
        Assert.DoesNotContain("token", entry.Message, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>WI-133 R1.4, TASK-007: a tracked run follows the launch's flag, so a Feature run is never told the operator is watching.</summary>
    [Fact]
    public void Start_OperatorPresentFalse_ScriptNeverSaysOperatorIsWatching()
    {
        using var directory = new TestDirectory();
        var (opener, table) = Window();
        using var launcher = Launcher(opener, table);

        launcher.Start(Launch(directory) with { OperatorPresent = false });

        var text = File.ReadAllText(opener.Opened.Single());
        Assert.DoesNotContain("operator is watching", text);
        Assert.Contains("may be unattended", text);
    }

    /// <summary>WI-133 R1.5: AI Assistance is a conversation the operator drives.</summary>
    [Fact]
    public void StartAssist_OperatorPresentTrue()
    {
        using var directory = new TestDirectory();
        var (opener, table) = Window();
        using var launcher = Launcher(opener, table);

        launcher.StartAssist(Launch(directory));

        Assert.Contains("The operator is watching this session and may answer your questions here", File.ReadAllText(opener.Opened.Single()));
    }

    [Fact]
    public void StartAssist_UsesTheBeta12Script_AndRecordsNothing()
    {
        using var directory = new TestDirectory();
        var (opener, table) = Window();
        using var launcher = Launcher(opener, table);

        var pid = launcher.StartAssist(Launch(directory));

        Assert.Equal(4242, pid);
        var text = File.ReadAllText(opener.Opened.Single());
        Assert.DoesNotContain("DEVCRAFT_RUN_ID", text);
        Assert.DoesNotContain(".stop", text);
        Assert.Contains("You can close this window.", text);
        Assert.Empty(table.Signals);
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
