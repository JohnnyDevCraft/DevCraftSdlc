namespace DevCraft.Core.ManagerSync;

/// <summary>
/// The retry wait after failed cycles (TASK-104, R5): the interval doubled once per consecutive failure, capped at 15
/// minutes (or at the interval when that is longer, so a failure never retries sooner than a success would), then
/// shortened by up to a fifth at random so many installations do not retry in step. Never shorter than the interval.
/// </summary>
public sealed class ManagerSyncBackoff(Func<double>? jitter = null)
{
    /// <summary>The longest wait a failure adds.</summary>
    public static readonly TimeSpan Cap = TimeSpan.FromMinutes(15);

    /// <summary>The largest share of the wait jitter removes.</summary>
    public const double JitterFraction = 0.2;

    private readonly Func<double> _jitter = jitter ?? Random.Shared.NextDouble;

    /// <summary>The wait after <paramref name="failures"/> consecutive failures; the interval itself after none.</summary>
    public TimeSpan Delay(TimeSpan interval, int failures)
    {
        if (failures <= 0)
        {
            return interval;
        }

        var cap = interval > Cap ? interval : Cap;
        var doubled = interval.TotalSeconds * Math.Pow(2, Math.Min(failures, 30));
        var wait = Math.Min(doubled, cap.TotalSeconds) * (1 - JitterFraction * Math.Clamp(_jitter(), 0, 1));
        return TimeSpan.FromSeconds(Math.Max(wait, interval.TotalSeconds));
    }
}
