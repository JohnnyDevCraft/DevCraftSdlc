namespace DevCraft.Core.Automation;

/// <summary>
/// The files a tracked run's supervisor script and DevCraft use to talk (Spec R5.7, R4.4), all named after the run id in
/// the run-log folder: <c>.pid</c> (script PID), <c>.go</c> / <c>.abort</c> (start handshake), <c>.stop</c> (DevCraft
/// is stopping the session), <c>.exit</c> (the agent's exit code) and <c>.tty</c> (the window's tty). They are liveness
/// and control signals only; no marker ever decides a run's outcome.
/// </summary>
public sealed record SessionMarkers(string Base)
{
    public const string PidExtension = ".pid";
    public const string GoExtension = ".go";
    public const string AbortExtension = ".abort";
    public const string StopExtension = ".stop";
    public const string ExitExtension = ".exit";
    public const string TtyExtension = ".tty";

    public string Pid => Base + PidExtension;
    public string Go => Base + GoExtension;
    public string Abort => Base + AbortExtension;
    public string Stop => Base + StopExtension;
    public string Exit => Base + ExitExtension;
    public string Tty => Base + TtyExtension;

    public static SessionMarkers For(string runLogFolder, Guid runId) => new(Path.Combine(runLogFolder, runId.ToString("N")));

    /// <summary>The run id a marker file belongs to, or null for any other file.</summary>
    public static Guid? RunIdOf(string path) => Guid.TryParseExact(Path.GetFileNameWithoutExtension(path), "N", out var id) ? id : null;

    /// <summary>True when a command line runs the tracked script of <paramref name="runId"/> on any platform (TASK-068).</summary>
    public static bool IsScriptOf(string? commandLine, Guid runId)
    {
        var name = runId.ToString("N");
        return commandLine is not null
               && new[] { ".sh", ".command", ".ps1" }.Any(ext => commandLine.Contains(name + ext, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Removes markers left by an earlier attempt with the same run id.</summary>
    public void Clear()
    {
        foreach (var file in new[] { Pid, Go, Abort, Stop, Exit, Tty })
        {
            File.Delete(file);
        }
    }

    /// <summary>Creates a marker file; an existing marker is left as it is.</summary>
    public static void Touch(string path)
    {
        if (!File.Exists(path))
        {
            File.WriteAllText(path, "");
        }
    }
}
