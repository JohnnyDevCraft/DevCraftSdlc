using DevCraft.Core;

namespace DevCraft.Service.Tests.ManagerSync.Directives;

/// <summary>A local clock set apart from the real one, as on a machine whose clock is wrong.</summary>
public sealed class DirectiveClock(TimeSpan skew) : IClock
{
    public DateTime UtcNow => DateTime.UtcNow + skew;
}
