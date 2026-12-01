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

public sealed class ProcessTerminalOpener(OperatorShell shell) : ITerminalOpener
{
    public void Open(string scriptFile, string workingDirectory)
    {
        var platform = TerminalCommand.Current;
        var (file, arguments) = TerminalCommand.For(platform, scriptFile, shell.Executable, TerminalCommand.OnPath);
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

        using var process = Process.Start(info) ?? throw new InvalidOperationException($"Could not start {file}.");
        if (platform != TerminalPlatform.Windows && process.WaitForExit(TimeSpan.FromSeconds(10)) && process.ExitCode != 0)
        {
            throw new InvalidOperationException($"{file} could not open a console window (exit {process.ExitCode}).");
        }
    }
}
