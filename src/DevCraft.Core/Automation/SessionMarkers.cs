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
    public const string WaitExtension = ".wait";
    public const string LastExtension = ".last";

    public string Pid => Base + PidExtension;
    public string Go => Base + GoExtension;
    public string Abort => Base + AbortExtension;
    public string Stop => Base + StopExtension;
    public string Exit => Base + ExitExtension;
    public string Tty => Base + TtyExtension;

    /// <summary>Written by the Claude Code hooks when the agent sits at its prompt; operator input removes it (WI-133).</summary>
    public string Wait => Base + WaitExtension;

    /// <summary>The Stop hook's payload, holding the agent's last message.</summary>
    public string Last => Base + LastExtension;

    /// <summary>The run's hook script and hook settings (WI-133 TASK-036).</summary>
    public string Hook => Base + ".hook.sh";

    public string Settings => Base + ".settings.json";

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
        foreach (var file in new[] { Pid, Go, Abort, Stop, Exit, Tty, Wait, Last, Last + ".tmp", Hook, Settings })
        {
            File.Delete(file);
        }
    }

    /// <summary>
    /// Removes the hook files when the run closes (WI-133 TASK-040): the wait and last-message markers, a <c>.last.tmp</c>
    /// left by a failed move, and the run's hook script and settings (PR #11 review nit 4).
    /// </summary>
    public void ClearWait()
    {
        foreach (var file in new[] { Wait, Last, Last + ".tmp", Hook, Settings })
        {
            File.Delete(file);
        }
    }

    /// <summary>The most of a Stop payload read back.</summary>
    private const int MaxLastBytes = 64 * 1024;

    /// <summary>The last message the Stop hook recorded, or null.</summary>
    public string? ReadLastMessage()
    {
        try
        {
            if (!File.Exists(Last))
            {
                return null;
            }

            using var stream = File.OpenRead(Last);
            var buffer = new byte[Math.Min(stream.Length, MaxLastBytes)];
            stream.ReadExactly(buffer);
            return LastMessageOf(System.Text.Encoding.UTF8.GetString(buffer));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary><c>last_assistant_message</c> from a Stop hook payload; text that is not JSON is returned as it is.</summary>
    public static string? LastMessageOf(string? payload)
    {
        if (string.IsNullOrWhiteSpace(payload))
        {
            return null;
        }

        try
        {
            using var document = System.Text.Json.JsonDocument.Parse(payload);
            return document.RootElement.ValueKind == System.Text.Json.JsonValueKind.Object
                   && document.RootElement.TryGetProperty("last_assistant_message", out var message)
                   && message.ValueKind == System.Text.Json.JsonValueKind.String
                ? message.GetString()
                : null;
        }
        catch (System.Text.Json.JsonException)
        {
            return payload.Trim();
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
