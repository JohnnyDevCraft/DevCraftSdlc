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
        ("x-terminal-emulator", ["-e"]),
        ("konsole", ["-e"]),
        ("xterm", ["-e"]),
    ];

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

                throw new InvalidOperationException(
                    "No terminal was found to open the agent in. Install gnome-terminal, konsole or xterm, or set the Work Item's automation to Full.");
        }
    }

    /// <summary>
    /// The launch for the selected terminal id (R12). An empty selection is the platform default. A selection that is
    /// unknown or not installed falls back to the default with a warning to log.
    /// </summary>
    public static TerminalLaunch Resolve(TerminalPlatform platform, string scriptFile, string windowsShell, string? selected, TerminalProbe probe)
    {
        string? warning = null;
        if (!string.IsNullOrWhiteSpace(selected))
        {
            var entry = TerminalCatalog.Find(platform, selected);
            if (entry is not null && SafeDetect(entry, probe))
            {
                return entry.Launch(scriptFile, windowsShell);
            }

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
                return other.Launch(scriptFile, windowsShell) with { Warning = warning };
            }
        }

        var (file, arguments) = For(platform, scriptFile, windowsShell, probe.OnPath);
        return new TerminalLaunch(file, arguments, warning);
    }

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
/// The script a console window runs: it records its process ID, runs the agent in the operator's shell, and writes an
/// exit marker when the agent ends so DevCraft knows the session is over even if the window stays open.
/// </summary>
public static class TerminalScripts
{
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
                fallback = TerminalCommand.Resolve(current, scriptFile, shell.Executable, null, terminals);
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
        var (file, arguments) = (launch.File, launch.Arguments);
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
            throw new InvalidOperationException($"{file} could not open a console window (exit {process.ExitCode}).");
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
