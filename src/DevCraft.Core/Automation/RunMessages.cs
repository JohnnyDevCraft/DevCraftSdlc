namespace DevCraft.Core.Automation;

/// <summary>The Feature and Work Item log texts for run endings DevCraft writes itself (Spec R3.5, R10). One place per text.</summary>
public static class RunMessages
{
    public const string ExitedWithoutReport = "The agent exited without completing the step.";
    public const string WindowClosed = "The agent's terminal window was closed before the agent completed the step.";
    public const string Canceled = "The run was canceled; DevCraft stopped its agent and closed its terminal window.";
    public const string ServiceStopped = "The run was stopped because the DevCraft service stopped. It starts again under the stage rules when the service is back.";
    public const string ServiceRestarted = "The run was stopped because the DevCraft service restarted. It starts again under the stage rules.";
    public const string ReleasedAfterRestart = "The run was released after the service restarted: its agent process no longer exists.";
    public const string Stopping = "The DevCraft service is stopping; no new agent runs can start. Try again after it restarts.";

    /// <summary>What the operator does after a resolver failed, timed out or could not start (WI-133 R4.3).</summary>
    public const string ResolverAction = "Press Run to retry, or answer in the Feature log and Unblock.";

    /// <summary>
    /// A confirmed input wait (WI-133 R6.3, R6.4, Analysis A10). Labelled as the agent's last message, never as a question
    /// the agent asked, and sanitized before it is saved.
    /// </summary>
    public static string InputWait(string? sanitizedLastMessage) => sanitizedLastMessage is null
        ? "The agent stopped at its prompt without reporting. DevCraft has no record of its last message."
        : $"The agent stopped at its prompt without reporting. Its last message, sanitized: {sanitizedLastMessage}";

    public static string TimedOut(TimeSpan timeout) => $"The agent was stopped after the {timeout.TotalMinutes:0}-minute timeout.";

    public static string TerminalFellBack(string preferred, string? used) =>
        $"The preferred terminal '{preferred}' is not available on this machine, so the run opened in '{used ?? "the platform default"}'. Choose an installed terminal in Settings.";
}
