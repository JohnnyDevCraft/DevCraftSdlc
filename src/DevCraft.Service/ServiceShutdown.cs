namespace DevCraft.Service;

/// <summary>
/// How long a service stop may take (Spec R6.1, TASK-062). The stop sequence gets <see cref="Budget"/>: one stop grace
/// for every session at once plus the lock wait. The host allows a little more, and the systemd unit and launchd plist
/// allow 60 seconds, so the service manager never kills DevCraft while it is still stopping its agents.
/// </summary>
public static class ServiceShutdown
{
    public static readonly TimeSpan Budget = TimeSpan.FromSeconds(45);

    public static readonly TimeSpan HostTimeout = TimeSpan.FromSeconds(55);
}
