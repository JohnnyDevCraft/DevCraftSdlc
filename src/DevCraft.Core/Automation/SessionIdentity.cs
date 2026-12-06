namespace DevCraft.Core.Automation;

/// <summary>
/// Who a tracked run's terminal session is (Spec R5.1): the supervisor script's PID and start time, its Unix session id,
/// and the terminal it opened in. The run id doubles as the session token (<c>DEVCRAFT_RUN_ID</c>). Persisted on the
/// <see cref="Domain.AgentRun"/> before the agent is released, so a restarted service can find the session again and
/// never mistakes a reused PID for it.
/// </summary>
/// <param name="FellBackFrom">The preferred terminal id when it was missing and another terminal was used (R3.5).</param>
public sealed record SessionIdentity(
    Guid RunId,
    int LeaderPid,
    DateTime? LeaderStartedAt,
    int? SessionId,
    string? TerminalId,
    string? WindowHandle,
    string? FellBackFrom = null);
