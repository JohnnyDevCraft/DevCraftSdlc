using DevCraft.Core;

namespace DevCraft.Service.Tests.FeatureReads;

/// <summary>A clock that moves one minute forward every time it is read, so each written entry has its own time.</summary>
public sealed class SteppingClock(DateTime start) : IClock
{
    private DateTime _now = start;

    public DateTime UtcNow
    {
        get
        {
            lock (this)
            {
                _now = _now.AddMinutes(1);
                return _now;
            }
        }
    }

    public DateTime Peek()
    {
        lock (this)
        {
            return _now;
        }
    }
}
