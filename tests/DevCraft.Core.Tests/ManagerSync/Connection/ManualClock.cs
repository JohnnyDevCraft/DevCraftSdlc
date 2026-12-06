namespace DevCraft.Core.Tests.ManagerSync.Connection;

/// <summary>A clock the test moves by hand.</summary>
public sealed class ManualClock : IClock
{
    private DateTime _now = new(2026, 12, 5, 12, 0, 0, DateTimeKind.Utc);

    public DateTime UtcNow
    {
        get
        {
            lock (this)
            {
                return _now;
            }
        }
    }

    public void Advance(TimeSpan by)
    {
        lock (this)
        {
            _now += by;
        }
    }
}
