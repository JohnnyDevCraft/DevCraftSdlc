using System.Diagnostics;

namespace DevCraft.Core.ServiceControl;

/// <summary>Bounded waits on elapsed time, not the wall clock, which jumps when the computer sleeps.</summary>
public sealed class WaitClock(Func<TimeSpan>? elapsed = null, Action<TimeSpan>? sleep = null)
{
    private static readonly TimeSpan DefaultPoll = TimeSpan.FromMilliseconds(250);

    private readonly Func<TimeSpan> _elapsed = elapsed ?? StartWatch();
    private readonly Action<TimeSpan> _sleep = sleep ?? Thread.Sleep;

    public TimeSpan Elapsed => _elapsed();

    public void Sleep(TimeSpan time) => _sleep(time);

    /// <summary>Waits until <paramref name="done"/>, checking at once and then on every poll; false when <paramref name="limit"/> passed first.</summary>
    public bool Until(Func<bool> done, TimeSpan limit, TimeSpan? poll = null)
    {
        var end = Elapsed + limit;
        while (!done())
        {
            if (Elapsed >= end)
            {
                return false;
            }

            Sleep(poll ?? DefaultPoll);
        }

        return true;
    }

    private static Func<TimeSpan> StartWatch()
    {
        var watch = Stopwatch.StartNew();
        return () => watch.Elapsed;
    }
}
