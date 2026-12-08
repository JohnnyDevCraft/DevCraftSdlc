namespace DevCraft.Core.Domain;

/// <summary>
/// Why a run ended or is being stopped (Spec R4.6, R10). A stop request stores the reason with
/// <see cref="AgentRun.StopRequestedAt"/> in one save, so a run whose agent dies mid-stop, or a service that crashes
/// mid-stop, still closes with the outcome the reason maps to.
/// </summary>
public enum AgentRunEndReason
{
    /// <summary>The agent reported through the API; DevCraft then stopped the session.</summary>
    Report,

    /// <summary>The operator canceled the run.</summary>
    Cancel,

    /// <summary>The agent exited before it reported.</summary>
    Exit,

    /// <summary>The terminal window closed (the supervisor script is gone) before the agent reported.</summary>
    WindowClosed,

    /// <summary>The DevCraft service stopped.</summary>
    ServiceStop,

    /// <summary>The DevCraft service restarted and found the session still running.</summary>
    Restart,

    /// <summary>A managed Feature run or an unattended run passed the agent timeout (WI-133 R6.1).</summary>
    Timeout,

    /// <summary>The terminal could not be opened or the session could not be recorded.</summary>
    LaunchFailed,

    /// <summary>
    /// The agent stopped at its prompt without reporting: a Claude Code wait marker stood for the input-wait grace with no
    /// operator input (WI-133 R6.3, PD8). Stored as text, so no schema change; never sent to DevCraft Manager (PD2).
    /// </summary>
    InputWait,
}
