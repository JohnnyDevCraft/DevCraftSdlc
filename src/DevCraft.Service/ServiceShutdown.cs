namespace DevCraft.Service;

/// <summary>
/// How long a service stop may take (Spec R6.1, TASK-062, code review #1). The whole stop is one deadline,
/// <see cref="Budget"/>: the loop-lock wait may use all of it except <see cref="ForceReserve"/>, and the stop grace given
/// to the sessions shrinks to what is left minus that reserve, so the force pass and the window closes always run before
/// the deadline. <see cref="HostTimeout"/> runs at the same time as the budget, not after it: a stop takes the longer of
/// the two, never their sum. The host timeout is used up only by a request that stays open, so every long request must end
/// on <c>ApplicationStopping</c> (WI-160 R14). The systemd unit, launchd plist and Windows stop allow 60 seconds, so the
/// service manager never kills DevCraft while it is still stopping its agents.
/// </summary>
public static class ServiceShutdown
{
    public static readonly TimeSpan Budget = TimeSpan.FromSeconds(45);

    public static readonly TimeSpan HostTimeout = TimeSpan.FromSeconds(55);

    /// <summary>Kept back for forcing the sessions that ignored the graceful stop and closing every window.</summary>
    public static readonly TimeSpan ForceReserve = TimeSpan.FromSeconds(15);

    /// <summary>The longest the stop may wait for the automation loop's lock.</summary>
    public static TimeSpan LockWait(TimeSpan budget) => budget > ForceReserve ? budget - ForceReserve : TimeSpan.Zero;

    /// <summary>The graceful-stop wait that still leaves the force reserve before the deadline, never more than the configured grace.</summary>
    public static TimeSpan GraceLeft(TimeSpan remaining, TimeSpan stopGrace)
    {
        var left = remaining - ForceReserve;
        return left <= TimeSpan.Zero ? TimeSpan.Zero : left < stopGrace ? left : stopGrace;
    }
}
