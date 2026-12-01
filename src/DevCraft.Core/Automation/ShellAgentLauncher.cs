using System.Collections.Concurrent;
using System.Diagnostics;

namespace DevCraft.Core.Automation;

/// <summary>
/// Starts agents through the operator's shell with the prompt file on stdin and writes their output to a run log. An
/// interactive launch opens the agent in a console window instead (RT-12).
/// </summary>
public sealed class ShellAgentLauncher(OperatorShell shell, ITerminalOpener? terminal = null, TimeSpan? windowWait = null) : IAgentLauncher
{
    private readonly ConcurrentDictionary<int, Process> _processes = new();
    private readonly ConcurrentDictionary<int, string> _exitMarkers = new();
    private readonly ITerminalOpener _terminal = terminal ?? new ProcessTerminalOpener(shell);

    /// <summary>Raised when a started agent process exits, so the service can tick at once.</summary>
    public event Action<int>? Exited;

    public int Start(AgentLaunch launch)
    {
        Directory.CreateDirectory(launch.WorkingDirectory);
        if (launch.Interactive)
        {
            return StartInteractive(launch);
        }

        var command = AgentCommandBuilder.Build(launch.System, launch.Model, launch.ThinkingLevel, launch.PromptFile, shell, OperatingSystem.IsWindows());
        var process = new Process { StartInfo = shell.CreateStartInfo(command, launch.WorkingDirectory), EnableRaisingEvents = true };
        if (!process.Start())
        {
            throw new InvalidOperationException($"Could not start {shell.Executable}.");
        }

        process.StandardInput.Close();
        var log = new StreamWriter(launch.LogFile, append: true) { AutoFlush = true };
        log.WriteLine($"$ {command}");
        var gate = new object();
        process.OutputDataReceived += (_, e) => { if (e.Data is not null) { lock (gate) { log.WriteLine(e.Data); } } };
        process.ErrorDataReceived += (_, e) => { if (e.Data is not null) { lock (gate) { log.WriteLine(e.Data); } } };
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        var pid = process.Id;
        process.Exited += (_, _) =>
        {
            process.WaitForExit();
            lock (gate)
            {
                log.WriteLine($"[exit {process.ExitCode}]");
                log.Dispose();
            }

            Exited?.Invoke(pid);
        };
        _processes[pid] = process;
        return pid;
    }

    private int StartInteractive(AgentLaunch launch)
    {
        var platform = TerminalCommand.Current;
        var folder = Path.GetDirectoryName(Path.GetFullPath(launch.LogFile))!;
        Directory.CreateDirectory(folder);
        var script = Path.Combine(folder, $"{launch.RunId:N}{TerminalCommand.ScriptExtension(platform)}");
        var pidFile = Path.ChangeExtension(script, ".pid");
        var exitFile = Path.ChangeExtension(script, ".exit");
        File.Delete(pidFile);
        File.Delete(exitFile);
        var command = AgentCommandBuilder.BuildInteractive(launch.System, launch.Model, launch.ThinkingLevel, launch.PromptFile, shell);
        var windows = platform == TerminalPlatform.Windows;
        File.WriteAllText(script, windows
            ? TerminalScripts.Windows(shell, command, launch.WorkingDirectory, pidFile, exitFile)
            : TerminalScripts.Unix(shell, command, launch.WorkingDirectory, pidFile, exitFile));
        if (!windows)
        {
            File.SetUnixFileMode(script, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        File.AppendAllText(launch.LogFile, $"$ {command}{Environment.NewLine}[interactive session in a console window; output is not captured here]{Environment.NewLine}");
        _terminal.Open(script, launch.WorkingDirectory);

        var deadline = DateTime.UtcNow + (windowWait ?? TimeSpan.FromSeconds(30));
        while (DateTime.UtcNow < deadline)
        {
            if (File.Exists(pidFile) && int.TryParse(File.ReadAllText(pidFile).Trim(), out var pid))
            {
                _exitMarkers[pid] = exitFile;
                return pid;
            }

            Thread.Sleep(100);
        }

        throw new InvalidOperationException("The console window for the agent did not start.");
    }

    public bool IsAlive(int processId)
    {
        if (_exitMarkers.TryGetValue(processId, out var exitFile) && File.Exists(exitFile))
        {
            return false;
        }

        if (_processes.TryGetValue(processId, out var tracked))
        {
            return !tracked.HasExited;
        }

        try
        {
            using var process = Process.GetProcessById(processId);
            return !process.HasExited;
        }
        catch (ArgumentException)
        {
            return false;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    /// <summary>
    /// Stops an agent this launcher started. A process ID recorded by an earlier service instance may since have been
    /// reused by an unrelated process, so untracked IDs are never killed.
    /// </summary>
    public void Stop(int processId)
    {
        if (_exitMarkers.TryRemove(processId, out _))
        {
            try
            {
                using var window = Process.GetProcessById(processId);
                window.Kill(entireProcessTree: true);
            }
            catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
            {
            }

            return;
        }

        if (!_processes.TryRemove(processId, out var tracked))
        {
            return;
        }

        try
        {
            tracked.Kill(entireProcessTree: true);
        }
        catch (InvalidOperationException)
        {
        }
    }
}
