using System.Diagnostics;

namespace DevCraft.Core.Automation;

/// <summary>Opens a script in a new console window the operator can type into (RT-12).</summary>
public interface ITerminalOpener
{
    void Open(string scriptFile, string workingDirectory);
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
/// are imported from the systemd user manager when the service lacks them.
/// </summary>
public sealed class ProcessTerminalOpener(OperatorShell shell, Func<string?>? selected = null, Logging.IServiceActivityLog? log = null) : ITerminalOpener
{
    private readonly Logging.IServiceActivityLog _log = log ?? Logging.NullServiceActivityLog.Instance;

    public void Open(string scriptFile, string workingDirectory)
    {
        var platform = TerminalCommand.Current;
        var probe = TerminalProbe.System();
        var choice = selected?.Invoke();
        var launch = TerminalCommand.Resolve(platform, scriptFile, shell.Executable, choice, probe);
        if (launch.Warning is not null)
        {
            Logging.ServiceActivityLogExtensions.Log(_log, Microsoft.Extensions.Logging.LogLevel.Warning, "Terminal", "resolve", launch.Warning);
        }

        try
        {
            Start(platform, launch, workingDirectory);
        }
        catch (Exception exception) when (!string.IsNullOrWhiteSpace(choice) && launch.Warning is null)
        {
            Logging.ServiceActivityLogExtensions.Log(_log, Microsoft.Extensions.Logging.LogLevel.Warning, "Terminal", "launch",
                $"The default terminal '{choice}' failed to open ({exception.Message}); trying the platform default.", exception);
            Start(platform, TerminalCommand.Resolve(platform, scriptFile, shell.Executable, null, probe), workingDirectory);
        }
    }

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
