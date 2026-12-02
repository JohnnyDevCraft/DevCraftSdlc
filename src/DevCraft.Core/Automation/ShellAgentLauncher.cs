using System.Collections.Concurrent;
using System.Diagnostics;
using DevCraft.Core.Logging;
using Microsoft.Extensions.Logging;

namespace DevCraft.Core.Automation;

/// <summary>
/// Starts agents through the operator's shell with the prompt file on stdin and writes their output to a run log. An
/// interactive launch opens the agent in a console window instead (RT-12).
/// </summary>
public sealed class ShellAgentLauncher(
    OperatorShell shell,
    ITerminalOpener? terminal = null,
    TimeSpan? windowWait = null,
    IServiceActivityLog? log = null,
    Mcp.McpLaunch? mcp = null) : IAgentLauncher
{
    /// <summary>First output line of a headless run: the PATH the agent's shell sees (R10.3).</summary>
    public const string PathMarker = "DEVCRAFT_PATH=";

    private const int OutputLimit = 64 * 1024;
    private readonly IServiceActivityLog _log = log ?? NullServiceActivityLog.Instance;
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

        var windows = OperatingSystem.IsWindows();
        var agentCommand = AgentCommandBuilder.Build(launch.System, launch.Model, launch.ThinkingLevel, launch.PromptFile, shell, windows, mcp);
        var command = windows
            ? $"Write-Output \"{PathMarker}$env:PATH\"; {agentCommand}"
            : $"echo \"{PathMarker}$PATH\"; {agentCommand}";
        var started = _log.Now;
        var process = new Process { StartInfo = shell.CreateStartInfo(command, launch.WorkingDirectory), EnableRaisingEvents = true };
        try
        {
            if (!process.Start())
            {
                throw new InvalidOperationException($"Could not start {shell.Executable}.");
            }
        }
        catch (Exception exception)
        {
            _log.Write(new ServiceLogEntry(Guid.NewGuid(), started, _log.Now, LogLevel.Error, "Agent", "headless",
                $"{launch.System.Name} could not be started: {exception.Message}", exception.ToString(), Related(launch),
                Details(launch, agentCommand, null, null, exception.Message)));
            throw;
        }

        process.StandardInput.Close();
        var log = new StreamWriter(launch.LogFile, append: true) { AutoFlush = true };
        log.WriteLine($"$ {agentCommand}");
        var gate = new object();
        var output = new Queue<string>();
        var outputLength = 0;
        string? childPath = null;
        void Capture(string? line)
        {
            if (line is null)
            {
                return;
            }

            lock (gate)
            {
                log.WriteLine(line);
                if (childPath is null && line.StartsWith(PathMarker, StringComparison.Ordinal))
                {
                    childPath = line[PathMarker.Length..];
                    return;
                }

                output.Enqueue(line);
                outputLength += line.Length + 1;
                while (outputLength > OutputLimit && output.Count > 1)
                {
                    outputLength -= output.Dequeue().Length + 1;
                }
            }
        }

        process.OutputDataReceived += (_, e) => Capture(e.Data);
        process.ErrorDataReceived += (_, e) => Capture(e.Data);
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        var pid = process.Id;
        process.Exited += (_, _) =>
        {
            process.WaitForExit();
            int exitCode = process.ExitCode;
            string text;
            lock (gate)
            {
                log.WriteLine($"[exit {exitCode}]");
                log.Dispose();
                text = string.Join('\n', output);
            }

            _log.Write(new ServiceLogEntry(Guid.NewGuid(), started, _log.Now, exitCode == 0 ? LogLevel.Information : LogLevel.Error,
                "Agent", "headless", $"{launch.System.Name} exited with code {exitCode}.", null, Related(launch),
                Details(launch, agentCommand, childPath, exitCode, text)));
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
        var command = AgentCommandBuilder.BuildInteractive(launch.System, launch.Model, launch.ThinkingLevel, launch.PromptFile, shell, mcp);
        var windows = platform == TerminalPlatform.Windows;
        File.WriteAllText(script, windows
            ? TerminalScripts.Windows(shell, command, launch.WorkingDirectory, pidFile, exitFile)
            : TerminalScripts.Unix(shell, command, launch.WorkingDirectory, pidFile, exitFile));
        if (!windows)
        {
            File.SetUnixFileMode(script, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        File.AppendAllText(launch.LogFile, $"$ {command}{Environment.NewLine}[interactive session in a console window; output is not captured here]{Environment.NewLine}");
        var started = _log.Now;
        TerminalLaunch terminal;
        try
        {
            terminal = _terminal.Open(script, launch.WorkingDirectory);
        }
        catch (Exception exception)
        {
            var reason = exception.Message.StartsWith(ProcessTerminalOpener.CouldNotOpen, StringComparison.Ordinal)
                ? exception.Message
                : $"{ProcessTerminalOpener.CouldNotOpen} {exception.Message}";
            _log.Write(new ServiceLogEntry(Guid.NewGuid(), started, _log.Now, LogLevel.Error, "Agent", "interactive",
                $"The console window for {launch.System.Name} could not be opened. {reason}", exception.ToString(), Related(launch),
                Details(launch, command, null, null, exception.Message)));
            throw new InvalidOperationException(reason, exception);
        }

        var wait = windowWait ?? TimeSpan.FromSeconds(30);
        var deadline = DateTime.UtcNow + wait;
        while (DateTime.UtcNow < deadline)
        {
            if (File.Exists(pidFile) && int.TryParse(File.ReadAllText(pidFile).Trim(), out var pid))
            {
                _exitMarkers[pid] = exitFile;
                _log.Write(new ServiceLogEntry(Guid.NewGuid(), started, _log.Now, LogLevel.Information, "Agent", "interactive",
                    $"{launch.System.Name} started in a console window. Terminal: {ProcessTerminalOpener.Describe(terminal)}", null, Related(launch),
                    Details(launch, command, null, null, "")));
                return pid;
            }

            Thread.Sleep(100);
        }

        var timeout = $"{ProcessTerminalOpener.CouldNotOpen} {ProcessTerminalOpener.Describe(terminal)} ran, but the console window for the agent did not start within {wait.TotalSeconds:0.#} s.";
        _log.Write(new ServiceLogEntry(Guid.NewGuid(), started, _log.Now, LogLevel.Error, "Agent", "interactive",
            timeout, null, Related(launch), Details(launch, command, null, null, "")));
        throw new InvalidOperationException(timeout);
    }

    private static Dictionary<string, string> Related(AgentLaunch launch) => new() { ["runId"] = launch.RunId.ToString() };

    private AgentLogDetails Details(AgentLaunch launch, string command, string? childPath, int? exitCode, string output) =>
        new(shell.Executable, command, launch.System.ResolvedPath, launch.WorkingDirectory, childPath, exitCode, false, output, launch.LogFile);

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
