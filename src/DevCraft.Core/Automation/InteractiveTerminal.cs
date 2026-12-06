using System.Diagnostics;

namespace DevCraft.Core.Automation;

/// <summary>Opens a script in a new console window the operator can type into (RT-12).</summary>
public interface ITerminalOpener
{
    /// <summary>
    /// Opens the window and returns the terminal program and arguments that opened it, for the service log (WI-4 R3.5).
    /// Throws when no window could be opened; there is never a headless fallback.
    /// </summary>
    TerminalLaunch Open(string scriptFile, string workingDirectory);
}

public enum TerminalPlatform
{
    MacOS,
    Linux,
    Windows,
}

/// <summary>The program and arguments that open a console window running a script.</summary>
public static class TerminalCommand
{
    private static readonly (string Name, string[] Prefix)[] LinuxTerminals =
    [
        ("gnome-terminal", ["--"]),
        ("ptyxis", ["--"]),
        ("x-terminal-emulator", ["-e"]),
        ("konsole", ["-e"]),
        ("xterm", ["-e"]),
    ];

    /// <summary>Every agent run needs a terminal; there is no background fallback (Spec R7.2).</summary>
    public const string NoTerminalFound =
        "No terminal was found to open the agent in. Install GNOME Terminal, Ptyxis, Konsole or xterm, or choose an installed terminal in DevCraft Settings, then run the step again.";

    public static TerminalPlatform Current =>
        OperatingSystem.IsWindows() ? TerminalPlatform.Windows : OperatingSystem.IsMacOS() ? TerminalPlatform.MacOS : TerminalPlatform.Linux;

    public static (string File, string[] Arguments) For(TerminalPlatform platform, string scriptFile, string windowsShell, Func<string, bool> installed)
    {
        switch (platform)
        {
            case TerminalPlatform.MacOS:
                return ("/usr/bin/open", ["-a", "Terminal", scriptFile]);
            case TerminalPlatform.Windows:
                return (windowsShell, ["-NoLogo", "-ExecutionPolicy", "Bypass", "-File", scriptFile]);
            default:
                foreach (var (name, prefix) in LinuxTerminals)
                {
                    if (installed(name))
                    {
                        return (name, [.. prefix, "/bin/sh", scriptFile]);
                    }
                }

                throw new InvalidOperationException(NoTerminalFound);
        }
    }

    /// <summary>
    /// The launch for the selected terminal id (R12). An empty selection is the platform default. A selection that is
    /// unknown or not installed falls back to the default with a warning to log.
    /// </summary>
    public static TerminalLaunch Resolve(TerminalPlatform platform, string scriptFile, string windowsShell, string? selected, TerminalProbe probe)
    {
        string? warning = null;
        string? fellBackFrom = null;
        if (!string.IsNullOrWhiteSpace(selected))
        {
            var entry = TerminalCatalog.Find(platform, selected);
            if (entry is not null && SafeDetect(entry, probe))
            {
                return entry.Launch(scriptFile, windowsShell);
            }

            fellBackFrom = selected.Trim();
            warning = entry is null
                ? $"The default terminal '{selected}' is not known on this platform; using the platform default."
                : $"The default terminal '{selected}' ({entry.Name}) is not installed; using the platform default.";
        }

        if (platform == TerminalPlatform.Linux && !LinuxTerminals.Any(t => probe.OnPath(t.Name)))
        {
            // None of the classic defaults: any other installed terminal from the catalog.
            var other = TerminalCatalog.Discover(platform, probe).FirstOrDefault(t => t.Available).Entry;
            if (other is not null)
            {
                return other.Launch(scriptFile, windowsShell) with { Warning = warning, FellBackFrom = fellBackFrom };
            }
        }

        var (file, arguments) = For(platform, scriptFile, windowsShell, probe.OnPath);
        return new TerminalLaunch(file, arguments, warning, DefaultId(platform, file), fellBackFrom);
    }

    /// <summary>The catalog id of a platform-default launch, for logs and the run's recorded terminal.</summary>
    private static string DefaultId(TerminalPlatform platform, string file) => platform switch
    {
        TerminalPlatform.MacOS => "terminal",
        TerminalPlatform.Windows => Path.GetFileNameWithoutExtension(file).ToLowerInvariant() is "pwsh" ? "pwsh" : "powershell",
        _ => file,
    };

    private static bool SafeDetect(TerminalEntry entry, TerminalProbe probe)
    {
        try
        {
            return entry.Detect(probe);
        }
        catch (Exception)
        {
            return false;
        }
    }

    public static bool OnPath(string name) =>
        (Environment.GetEnvironmentVariable("PATH") ?? "")
        .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
        .Any(folder => File.Exists(Path.Combine(folder, name)));

    public static string ScriptExtension(TerminalPlatform platform) => platform switch
    {
        TerminalPlatform.MacOS => ".command",
        TerminalPlatform.Windows => ".ps1",
        _ => ".sh",
    };
}

/// <summary>
/// The scripts a console window runs. AI Assistance windows run <see cref="Unix"/> / <see cref="Windows"/>, unchanged
/// since beta.12: they record their PID, run the agent and leave the window to the operator (R5.6). Tracked agent runs
/// run <see cref="UnixTracked"/> / <see cref="WindowsTracked"/>: the DevCraft supervisor script (Spec R5.5, R5.7).
/// </summary>
public static class TerminalScripts
{
    /// <summary>How long a tracked script waits for <c>.go</c> before it exits without starting the agent.</summary>
    public static readonly TimeSpan StartWait = TimeSpan.FromSeconds(120);

    /// <summary>How long a window stays at its review prompt after an unexpected agent exit.</summary>
    public static readonly TimeSpan ReviewWait = TimeSpan.FromMinutes(10);

    /// <summary>
    /// After the agent exits, how long the script waits for DevCraft's <c>.stop</c> before saying the step is unfinished
    /// (longer than the 3 s report settle, so an agent that reported and quit never sees the message, code review #3);
    /// on Windows also the wait between the graceful and the forced <c>taskkill</c> (code review #4).
    /// </summary>
    public const int ExitSettleSeconds = 5;

    public static string Unix(OperatorShell shell, string command, string workingDirectory, string pidFile, string exitFile) =>
        $"""
        #!/bin/sh
        cd {shell.Quote(workingDirectory)} || exit 1
        echo $$ > {shell.Quote(pidFile)}
        printf '\033]0;DevCraft agent\007'
        {shell.Quote(shell.Executable)} -l -i -c {shell.Quote(command)}
        code=$?
        echo "$code" > {shell.Quote(exitFile)}
        echo
        echo "DevCraft: the agent exited ($code). You can close this window."

        """.Replace("\r\n", "\n");

    public static string Windows(OperatorShell shell, string command, string workingDirectory, string pidFile, string exitFile) =>
        $"""
        $Host.UI.RawUI.WindowTitle = 'DevCraft agent'
        Set-Location -LiteralPath {shell.Quote(workingDirectory)}
        $PID | Set-Content -LiteralPath {shell.Quote(pidFile)}
        {command}
        $code = $LASTEXITCODE
        "$code" | Set-Content -LiteralPath {shell.Quote(exitFile)}
        Write-Host ''
        Write-Host "DevCraft: the agent exited ($code). Press Enter to close this window."
        [void](Read-Host)

        """;

    /// <summary>
    /// The Unix supervisor script of a tracked run. It exports the run token, records its PID (and tty), waits for the
    /// start handshake, runs the agent in the operator's login shell with a real TTY, and records the exit code. After a
    /// DevCraft stop (<c>.stop</c>) it exits at once so the window closes; after an unexpected exit it waits for Enter,
    /// <c>.stop</c>, SIGTERM/SIGHUP or the review limit, so the operator can read the output. The title is display only.
    /// </summary>
    public static string UnixTracked(OperatorShell shell, string command, string workingDirectory, SessionMarkers markers, Guid runId, string title,
        TimeSpan? startWait = null, TimeSpan? reviewWait = null)
    {
        var q = shell.Quote;
        var startTicks = (int)Math.Ceiling((startWait ?? StartWait).TotalSeconds * 5);
        var reviewSeconds = (int)Math.Ceiling((reviewWait ?? ReviewWait).TotalSeconds);
        return $"""
            #!/bin/sh
            cd {q(workingDirectory)} || exit 1
            DEVCRAFT_RUN_ID={q(runId.ToString())}
            export DEVCRAFT_RUN_ID
            echo $$ > {q(markers.Pid)}
            tty > {q(markers.Tty)} 2>/dev/null
            waited=0
            until [ -f {q(markers.Go)} ]; do
              if [ -f {q(markers.Abort)} ] || [ "$waited" -ge {startTicks} ]; then exit 0; fi
              sleep 0.2
              waited=$((waited + 1))
            done
            if [ -f {q(markers.Abort)} ]; then exit 0; fi
            printf '\033]0;%s\007' {q(CleanTitle(title))}
            {q(shell.Executable)} -l -i -c {q(command)}
            code=$?
            echo "$code" > {q(markers.Exit)}
            i=0
            while [ "$i" -lt {ExitSettleSeconds} ] && [ ! -f {q(markers.Stop)} ]; do sleep 1; i=$((i + 1)); done
            if [ -f {q(markers.Stop)} ]; then exit 0; fi
            echo
            echo "DevCraft: the agent exited ($code) and has not reported finishing the step. Press Enter to close this window; it closes by itself in {reviewSeconds / 60} minutes."
            ( i=0; while [ "$i" -lt {reviewSeconds} ] && [ ! -f {q(markers.Stop)} ]; do sleep 1; i=$((i + 1)); done; kill -TERM $$ 2>/dev/null ) &
            watcher=$!
            trap 'kill "$watcher" 2>/dev/null; exit 0' TERM HUP
            read -r _
            kill "$watcher" 2>/dev/null
            exit 0

            """.Replace("\r\n", "\n");
    }

    /// <summary>
    /// The Windows supervisor script of a tracked run [unverified]. Same handshake and markers as the Unix script; the
    /// agent runs from <paramref name="agentScript"/> as a child in the same console so the script can end its tree when
    /// <c>.stop</c> appears. No prompt after a DevCraft stop.
    /// </summary>
    public static string WindowsTracked(OperatorShell shell, string agentScript, string workingDirectory, SessionMarkers markers, Guid runId, string title,
        TimeSpan? startWait = null, TimeSpan? reviewWait = null)
    {
        var q = shell.Quote;
        var startTicks = (int)Math.Ceiling((startWait ?? StartWait).TotalSeconds * 10);
        var reviewSeconds = (int)Math.Ceiling((reviewWait ?? ReviewWait).TotalSeconds);
        return $$"""
            $Host.UI.RawUI.WindowTitle = {{q(CleanTitle(title))}}
            Set-Location -LiteralPath {{q(workingDirectory)}}
            $env:DEVCRAFT_RUN_ID = {{q(runId.ToString())}}
            $PID | Set-Content -LiteralPath {{q(markers.Pid)}}
            $waited = 0
            while (-not (Test-Path -LiteralPath {{q(markers.Go)}})) {
              if ((Test-Path -LiteralPath {{q(markers.Abort)}}) -or ($waited -ge {{startTicks}})) { exit 0 }
              Start-Sleep -Milliseconds 100
              $waited++
            }
            if (Test-Path -LiteralPath {{q(markers.Abort)}}) { exit 0 }
            $agent = Start-Process -FilePath {{q(shell.Executable)}} -ArgumentList @('-NoLogo', '-ExecutionPolicy', 'Bypass', '-File', {{q(agentScript)}}) -NoNewWindow -PassThru
            while (-not $agent.WaitForExit(500)) {
              if (Test-Path -LiteralPath {{q(markers.Stop)}}) {
                & taskkill.exe /T /PID $agent.Id 2>&1 | Out-Null
                if (-not $agent.WaitForExit({{ExitSettleSeconds * 1000}})) { & taskkill.exe /T /F /PID $agent.Id 2>&1 | Out-Null }
                'stopped' | Set-Content -LiteralPath {{q(markers.Exit)}}
                exit 0
              }
            }
            $code = $agent.ExitCode
            "$code" | Set-Content -LiteralPath {{q(markers.Exit)}}
            $settle = 0
            while ((-not (Test-Path -LiteralPath {{q(markers.Stop)}})) -and ($settle -lt {{ExitSettleSeconds}})) { Start-Sleep -Seconds 1; $settle++ }
            if (Test-Path -LiteralPath {{q(markers.Stop)}}) { exit 0 }
            Write-Host ''
            Write-Host "DevCraft: the agent exited ($code) and has not reported finishing the step. Press Enter to close this window; it closes by itself in {{reviewSeconds / 60}} minutes."
            $deadline = (Get-Date).AddSeconds({{reviewSeconds}})
            while ((Get-Date) -lt $deadline) {
              if (Test-Path -LiteralPath {{q(markers.Stop)}}) { exit 0 }
              if ([Console]::KeyAvailable -and [Console]::ReadKey($true).Key -eq 'Enter') { exit 0 }
              Start-Sleep -Milliseconds 250
            }
            exit 0

            """;
    }

    /// <summary>The agent command a Windows tracked script starts as its child.</summary>
    public static string WindowsAgent(OperatorShell shell, string command, string workingDirectory) =>
        $"""
        Set-Location -LiteralPath {shell.Quote(workingDirectory)}
        {command}
        exit $LASTEXITCODE

        """;

    /// <summary>A title without control characters, so it cannot end the escape sequence early.</summary>
    private static string CleanTitle(string title) => new(title.Where(c => !char.IsControl(c)).ToArray());
}

/// <summary>
/// Opens scripts in the operator's chosen terminal (<c>Terminal.Default</c>, R12). A missing selection or a failed
/// launch falls back once to the platform default, with a Warning in the service log. On Linux the display variables
/// are imported from the systemd user manager when the service lacks them. A failure names the terminal command that
/// was tried (WI-4 R3.5). <paramref name="platform"/>, <paramref name="probe"/> and <paramref name="start"/> replace
/// the real platform, installed-terminal probe and process start in tests.
/// </summary>
public sealed class ProcessTerminalOpener(
    OperatorShell shell,
    Func<string?>? selected = null,
    Logging.IServiceActivityLog? log = null,
    TerminalPlatform? platform = null,
    TerminalProbe? probe = null,
    Action<TerminalPlatform, TerminalLaunch, string>? start = null) : ITerminalOpener
{
    /// <summary>The start of every message about a terminal that did not open.</summary>
    public const string CouldNotOpen = "The interactive terminal could not be opened:";

    /// <summary>The fix when macOS cannot open a window for the service [unverified wording of the cause].</summary>
    public const string MacNoDesktop =
        "The DevCraft service must run in your logged-in macOS desktop session (the LaunchAgent that `devcraft service install` sets up), and the terminal app must be allowed to open. Log in to the Mac, then run the step again.";

    private readonly Logging.IServiceActivityLog _log = log ?? Logging.NullServiceActivityLog.Instance;
    private readonly Action<TerminalPlatform, TerminalLaunch, string> _start = start ?? Start;

    /// <summary>The terminal command as one line for logs and messages: the program, then each argument.</summary>
    public static string Describe(TerminalLaunch launch) => string.Join(' ', [launch.File, .. launch.Arguments]);

    public TerminalLaunch Open(string scriptFile, string workingDirectory)
    {
        var current = platform ?? TerminalCommand.Current;
        var terminals = probe ?? TerminalProbe.System();
        var choice = selected?.Invoke();
        var launch = Resolve(current, scriptFile, choice, terminals);
        if (launch.Warning is not null)
        {
            Logging.ServiceActivityLogExtensions.Log(_log, Microsoft.Extensions.Logging.LogLevel.Warning, "Terminal", "resolve", launch.Warning);
        }

        try
        {
            _start(current, launch, workingDirectory);
            return launch;
        }
        catch (Exception exception) when (!string.IsNullOrWhiteSpace(choice) && launch.Warning is null)
        {
            var failed = $"The default terminal '{choice}' ({Describe(launch)}) failed to open ({exception.Message})";
            TerminalLaunch fallback;
            try
            {
                fallback = TerminalCommand.Resolve(current, scriptFile, shell.Executable, null, terminals) with { FellBackFrom = choice!.Trim() };
            }
            catch (InvalidOperationException resolveError)
            {
                // Keep the reason the chosen terminal failed, in the log and in the error (R3.5).
                var message = $"{failed}, and no platform default terminal was found: {resolveError.Message}";
                Logging.ServiceActivityLogExtensions.Log(_log, Microsoft.Extensions.Logging.LogLevel.Warning, "Terminal", "launch", message, exception);
                throw new InvalidOperationException($"{CouldNotOpen} {message}", exception);
            }

            Logging.ServiceActivityLogExtensions.Log(_log, Microsoft.Extensions.Logging.LogLevel.Warning, "Terminal", "launch",
                $"{failed}; trying the platform default ({Describe(fallback)}).", exception);
            return StartOrExplain(current, fallback, workingDirectory);
        }
        catch (Exception exception)
        {
            throw Explain(launch, exception);
        }
    }

    private TerminalLaunch Resolve(TerminalPlatform current, string scriptFile, string? choice, TerminalProbe terminals)
    {
        try
        {
            return TerminalCommand.Resolve(current, scriptFile, shell.Executable, choice, terminals);
        }
        catch (InvalidOperationException exception)
        {
            throw new InvalidOperationException($"{CouldNotOpen} {exception.Message}", exception);
        }
    }

    private TerminalLaunch StartOrExplain(TerminalPlatform current, TerminalLaunch launch, string workingDirectory)
    {
        try
        {
            _start(current, launch, workingDirectory);
            return launch;
        }
        catch (Exception exception)
        {
            throw Explain(launch, exception);
        }
    }

    private static InvalidOperationException Explain(TerminalLaunch launch, Exception exception) =>
        new($"{CouldNotOpen} {Describe(launch)} failed: {exception.Message}", exception);

    private static void Start(TerminalPlatform platform, TerminalLaunch launch, string workingDirectory)
    {
        if (platform == TerminalPlatform.Linux)
        {
            TerminalScope.Open(launch, Environment.GetEnvironmentVariable, TerminalCommand.OnPath, TerminalScope.ScopeWorks,
                (file, arguments) => Start(platform, file, arguments, workingDirectory));
            return;
        }

        Start(platform, launch.File, launch.Arguments, workingDirectory);
    }

    private static void Start(TerminalPlatform platform, string file, string[] arguments, string workingDirectory)
    {
        var info = new ProcessStartInfo(file)
        {
            WorkingDirectory = workingDirectory,
            UseShellExecute = platform == TerminalPlatform.Windows,
            CreateNoWindow = false,
        };
        if (platform == TerminalPlatform.Windows)
        {
            // ShellExecute always gives a console program its own window; it takes one argument string.
            info.Arguments = string.Join(' ', arguments.Select(a => a.Contains(' ') ? $"\"{a}\"" : a));
        }
        else
        {
            foreach (var argument in arguments)
            {
                info.ArgumentList.Add(argument);
            }
        }

        if (platform == TerminalPlatform.Linux)
        {
            var (variables, error) = LinuxDisplay.Resolve(Environment.GetEnvironmentVariable, SystemdEnvironment);
            if (error is not null)
            {
                throw new InvalidOperationException(error);
            }

            foreach (var (key, value) in variables)
            {
                info.Environment[key] = value;
            }
        }

        using var process = Process.Start(info) ?? throw new InvalidOperationException($"Could not start {file}.");
        if (platform != TerminalPlatform.Windows && process.WaitForExit(TimeSpan.FromSeconds(10)) && process.ExitCode != 0)
        {
            throw new InvalidOperationException(platform == TerminalPlatform.MacOS
                ? $"{file} could not open a console window (exit {process.ExitCode}). {MacNoDesktop}"
                : $"{file} could not open a console window (exit {process.ExitCode}).");
        }
    }

    private static string? SystemdEnvironment()
    {
        var info = new ProcessStartInfo("systemctl") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        info.ArgumentList.Add("--user");
        info.ArgumentList.Add("show-environment");
        using var process = Process.Start(info);
        if (process is null)
        {
            return null;
        }

        var output = process.StandardOutput.ReadToEnd();
        return process.WaitForExit(TimeSpan.FromSeconds(5)) && process.ExitCode == 0 ? output : null;
    }
}
