using System.Collections.Concurrent;
using DevCraft.Core.Logging;
using Microsoft.Extensions.Logging;

namespace DevCraft.Core.Automation;

/// <summary>
/// Opens every tracked agent run in its own interactive terminal window, running the DevCraft supervisor script, and
/// returns the session's identity (Spec R1, R5). There is no headless path. AI Assistance windows open through
/// <see cref="StartAssist"/> with beta.12's script and are never tracked (R5.6).
/// </summary>
/// <param name="windowWait">How long to wait for the script to record its PID (default 30 s).</param>
/// <param name="processes">Reads the script's start time and session id; the platform's table by default.</param>
/// <param name="platform">Replaces the current platform in tests.</param>
public sealed class ShellAgentLauncher(
    OperatorShell shell,
    ITerminalOpener? terminal = null,
    TimeSpan? windowWait = null,
    IServiceActivityLog? log = null,
    Mcp.McpLaunch? mcp = null,
    IProcessTable? processes = null,
    TerminalPlatform? platform = null) : IAgentLauncher, IDisposable
{
    private readonly IServiceActivityLog _log = log ?? NullServiceActivityLog.Instance;
    private readonly ITerminalOpener _terminal = terminal ?? new ProcessTerminalOpener(shell);
    private readonly TerminalPlatform _platform = platform ?? TerminalCommand.Current;
    private readonly ConcurrentDictionary<string, FileSystemWatcher> _watchers = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<Guid, byte> _exited = new();
    private IProcessTable? _processes = processes;

    /// <summary>Raised once per run when its supervisor script writes the exit marker, so the service can tick at once (R6.3).</summary>
    public event Action<Guid>? Exited;

    /// <summary>Raised when a run's hooks write a wait marker, so the loop starts the input-wait grace at once (WI-133 TASK-038).</summary>
    public event Action<Guid>? WaitMarked;

    private IProcessTable Processes => _processes ??= SessionPlatform.ProcessTable();

    public SessionIdentity Start(AgentLaunch launch)
    {
        Directory.CreateDirectory(launch.WorkingDirectory);
        var folder = Path.GetDirectoryName(Path.GetFullPath(launch.LogFile))!;
        CreatePrivateFolder(folder);
        var markers = SessionMarkers.For(folder, launch.RunId);
        markers.Clear();
        var script = markers.Base + TerminalCommand.ScriptExtension(_platform);
        var command = AgentCommandBuilder.BuildInteractive(launch.System, launch.Model, launch.ThinkingLevel, launch.PromptFile, shell, mcp, launch.OperatorPresent,
            WaitHooks(launch, markers));
        var title = launch.Title ?? "DevCraft agent";
        if (_platform == TerminalPlatform.Windows)
        {
            var agentScript = markers.Base + ".agent.ps1";
            File.WriteAllText(agentScript, TerminalScripts.WindowsAgent(shell, command, launch.WorkingDirectory));
            File.WriteAllText(script, TerminalScripts.WindowsTracked(shell, agentScript, launch.WorkingDirectory, markers, launch.RunId, title));
        }
        else
        {
            WriteExecutable(script, TerminalScripts.UnixTracked(shell, command, launch.WorkingDirectory, markers, launch.RunId, title));
        }

        File.AppendAllText(launch.LogFile, $"$ {command}{Environment.NewLine}[interactive session in a console window; output is not captured here]{Environment.NewLine}");
        Watch(folder);
        var started = _log.Now;
        var opened = Open(launch, script, command, started);
        var pid = WaitForPid(markers.Pid);
        if (pid is null)
        {
            SessionMarkers.Touch(markers.Abort);
            throw Fail(launch, command, started,
                $"{ProcessTerminalOpener.CouldNotOpen} {ProcessTerminalOpener.Describe(opened)} ran, but the console window for the agent did not start within {Wait.TotalSeconds:0.#} s.");
        }

        var entry = Processes.Get(pid.Value);
        if (entry is null || (_platform != TerminalPlatform.Windows && entry.SessionId is null))
        {
            SessionMarkers.Touch(markers.Abort);
            throw Fail(launch, command, started,
                $"{ProcessTerminalOpener.CouldNotOpen} the console window started (PID {pid}), but DevCraft could not read its process and session, so it cannot supervise the agent.");
        }

        var tty = File.Exists(markers.Tty) ? File.ReadAllText(markers.Tty).Trim() : null;
        var identity = new SessionIdentity(launch.RunId, pid.Value, entry.StartedAt, entry.SessionId, opened.Id,
            string.IsNullOrWhiteSpace(tty) || !tty.StartsWith('/') ? null : tty, opened.FellBackFrom);
        _log.Write(new ServiceLogEntry(Guid.NewGuid(), started, _log.Now, LogLevel.Information, "Agent", "interactive",
            $"{launch.System.Name} opened in a console window. Terminal: {ProcessTerminalOpener.Describe(opened)} (terminal id {opened.Id ?? "unknown"}, script PID {pid}, session {entry.SessionId?.ToString() ?? "n/a"}).",
            null, Related(launch), Details(launch, command, null, "")));
        return identity;
    }

    /// <summary>
    /// Writes the run's hook script and settings when the input-wait signal applies, and returns the settings file
    /// (WI-133 TASK-036, TASK-037). A claude Feature run whose arguments turn hooks off is timeout-only, logged once.
    /// </summary>
    private string? WaitHooks(AgentLaunch launch, SessionMarkers markers)
    {
        if (InputWaitSignal.Applies(launch.System, launch.FeatureRun, _platform))
        {
            WritePrivate(markers.Hook, InputWaitSignal.HookScript(markers, shell), OwnerOnly);
            WritePrivate(markers.Settings, InputWaitSignal.Settings(markers.Hook, shell), UnixFileMode.UserRead | UnixFileMode.UserWrite);
            return markers.Settings;
        }

        if (launch.FeatureRun && _platform != TerminalPlatform.Windows && InputWaitSignal.IsClaude(launch.System))
        {
            _log.Write(new ServiceLogEntry(Guid.NewGuid(), _log.Now, _log.Now, LogLevel.Information, "Agent", "interactive",
                $"{launch.System.Name}'s interactive arguments pass --settings or --bare, so run {launch.RunId} gets no input-wait hooks: it is timeout-only.",
                null, Related(launch), null));
        }

        return null;
    }

    /// <summary>
    /// Opens an AI Assistance window with beta.12's script: the window stays with the operator, nothing is recorded or
    /// registered, and no stop, sweep or close ever reaches it (R5.6). Returns the script's PID.
    /// </summary>
    public int StartAssist(AgentLaunch launch)
    {
        Directory.CreateDirectory(launch.WorkingDirectory);
        var folder = Path.GetDirectoryName(Path.GetFullPath(launch.LogFile))!;
        CreatePrivateFolder(folder);
        var script = Path.Combine(folder, $"{launch.RunId:N}{TerminalCommand.ScriptExtension(_platform)}");
        var pidFile = Path.ChangeExtension(script, ".pid");
        var exitFile = Path.ChangeExtension(script, ".exit");
        File.Delete(pidFile);
        File.Delete(exitFile);
        // AI Assistance is always a conversation the operator drives (WI-133 R1.5).
        var command = AgentCommandBuilder.BuildInteractive(launch.System, launch.Model, launch.ThinkingLevel, launch.PromptFile, shell, mcp, operatorPresent: true);
        var windows = _platform == TerminalPlatform.Windows;
        if (windows)
        {
            File.WriteAllText(script, TerminalScripts.Windows(shell, command, launch.WorkingDirectory, pidFile, exitFile));
        }
        else
        {
            WriteExecutable(script, TerminalScripts.Unix(shell, command, launch.WorkingDirectory, pidFile, exitFile));
        }

        File.AppendAllText(launch.LogFile, $"$ {command}{Environment.NewLine}[interactive session in a console window; output is not captured here]{Environment.NewLine}");
        var started = _log.Now;
        var opened = Open(launch, script, command, started);
        var pid = WaitForPid(pidFile)
                  ?? throw Fail(launch, command, started,
                      $"{ProcessTerminalOpener.CouldNotOpen} {ProcessTerminalOpener.Describe(opened)} ran, but the console window for the agent did not start within {Wait.TotalSeconds:0.#} s.");
        _log.Write(new ServiceLogEntry(Guid.NewGuid(), started, _log.Now, LogLevel.Information, "Agent", "interactive",
            $"{launch.System.Name} started in a console window. Terminal: {ProcessTerminalOpener.Describe(opened)}", null, Related(launch),
            Details(launch, command, null, "")));
        return pid;
    }

    public void Dispose()
    {
        foreach (var watcher in _watchers.Values)
        {
            watcher.Dispose();
        }

        _watchers.Clear();
    }

    private TimeSpan Wait => windowWait ?? TimeSpan.FromSeconds(30);

    private const UnixFileMode OwnerOnly = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;

    /// <summary>
    /// The runs folder holds the scripts, prompts and session markers that decide what runs as the operator, so on
    /// macOS and Linux only the operator may read or write it, whatever the umask (security review #2).
    /// </summary>
    private static void CreatePrivateFolder(string folder)
    {
        if (OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(folder);
            return;
        }

        Directory.CreateDirectory(folder, OwnerOnly);
        File.SetUnixFileMode(folder, OwnerOnly);
    }

    /// <summary>Creates the script with mode 0700 from its first byte, so it is never writable by others.</summary>
    private static void WriteExecutable(string script, string contents) => WritePrivate(script, contents, OwnerOnly);

    private static void WritePrivate(string file, string contents, UnixFileMode mode)
    {
        if (OperatingSystem.IsWindows())
        {
            File.WriteAllText(file, contents);
            return;
        }

        File.Delete(file);
        using var stream = new FileStream(file, new FileStreamOptions
        {
            Mode = FileMode.CreateNew,
            Access = FileAccess.Write,
            UnixCreateMode = mode,
        });
        using var writer = new StreamWriter(stream);
        writer.Write(contents);
    }

    private TerminalLaunch Open(AgentLaunch launch, string script, string command, DateTime started)
    {
        try
        {
            return _terminal.Open(script, launch.WorkingDirectory);
        }
        catch (Exception exception)
        {
            var reason = exception.Message.StartsWith(ProcessTerminalOpener.CouldNotOpen, StringComparison.Ordinal)
                ? exception.Message
                : $"{ProcessTerminalOpener.CouldNotOpen} {exception.Message}";
            _log.Write(new ServiceLogEntry(Guid.NewGuid(), started, _log.Now, LogLevel.Error, "Agent", "interactive",
                $"{reason} (agent system {launch.System.Name})", exception.ToString(), Related(launch),
                Details(launch, command, null, exception.Message)));
            throw new InvalidOperationException(reason, exception);
        }
    }

    private int? WaitForPid(string pidFile)
    {
        var deadline = DateTime.UtcNow + Wait;
        while (DateTime.UtcNow < deadline)
        {
            if (File.Exists(pidFile) && int.TryParse(SafeRead(pidFile), out var pid))
            {
                return pid;
            }

            Thread.Sleep(100);
        }

        return null;
    }

    private static string SafeRead(string file)
    {
        try
        {
            return File.ReadAllText(file).Trim();
        }
        catch (IOException)
        {
            return "";
        }
    }

    private InvalidOperationException Fail(AgentLaunch launch, string command, DateTime started, string message)
    {
        _log.Write(new ServiceLogEntry(Guid.NewGuid(), started, _log.Now, LogLevel.Error, "Agent", "interactive",
            message, null, Related(launch), Details(launch, command, null, "")));
        return new InvalidOperationException(message);
    }

    /// <summary>Watches a run-log folder for exit and wait markers, so an agent exit, a closed window or a wait is handled in about a second.</summary>
    private void Watch(string folder)
    {
        _watchers.GetOrAdd(folder, path =>
        {
            var watcher = new FileSystemWatcher(path) { NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite };
            watcher.Filters.Add("*" + SessionMarkers.ExitExtension);
            watcher.Filters.Add("*" + SessionMarkers.WaitExtension);
            watcher.Created += (_, e) => OnMarker(e.FullPath);
            watcher.Changed += (_, e) => OnMarker(e.FullPath);
            watcher.EnableRaisingEvents = true;
            return watcher;
        });
    }

    /// <summary>How many exited runs are remembered to raise <see cref="Exited"/> once each.</summary>
    internal const int MaxRemembered = 256;

    private void OnMarker(string path)
    {
        if (path.EndsWith(SessionMarkers.WaitExtension, StringComparison.Ordinal))
        {
            if (SessionMarkers.RunIdOf(path) is Guid waiting)
            {
                WaitMarked?.Invoke(waiting);
            }

            return;
        }

        OnExitMarker(path);
    }

    private void OnExitMarker(string path)
    {
        if (SessionMarkers.RunIdOf(path) is not Guid runId)
        {
            return;
        }

        // Bounded (code review #5): a run raised again after a clear only costs one more coalesced tick.
        if (_exited.Count >= MaxRemembered)
        {
            _exited.Clear();
        }

        if (_exited.TryAdd(runId, 0))
        {
            Exited?.Invoke(runId);
        }
    }

    private static Dictionary<string, string> Related(AgentLaunch launch) => new() { ["runId"] = launch.RunId.ToString() };

    private AgentLogDetails Details(AgentLaunch launch, string command, int? exitCode, string output) =>
        new(shell.Executable, command, launch.System.ResolvedPath, launch.WorkingDirectory, null, exitCode, false, output, launch.LogFile);
}
