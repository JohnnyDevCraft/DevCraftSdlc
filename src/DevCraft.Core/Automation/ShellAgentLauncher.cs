using System.Collections.Concurrent;
using System.Diagnostics;

namespace DevCraft.Core.Automation;

/// <summary>
/// Starts agents through the operator's shell with the prompt file on stdin and writes their output to a run log.
/// </summary>
public sealed class ShellAgentLauncher(OperatorShell shell) : IAgentLauncher
{
    private readonly ConcurrentDictionary<int, Process> _processes = new();

    /// <summary>Raised when a started agent process exits, so the service can tick at once.</summary>
    public event Action<int>? Exited;

    public int Start(AgentLaunch launch)
    {
        Directory.CreateDirectory(launch.WorkingDirectory);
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

    public bool IsAlive(int processId)
    {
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
