namespace DevCraft.Core.Tests.ManagerSync;

/// <summary>A settable clock for the Manager sync tests.</summary>
internal sealed class FakeManagerClock(DateTime utcNow) : IClock
{
    public DateTime UtcNow { get; set; } = utcNow;
}
