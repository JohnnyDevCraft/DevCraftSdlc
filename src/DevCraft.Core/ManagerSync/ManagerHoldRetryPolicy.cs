namespace DevCraft.Core.ManagerSync;

/// <summary>
/// How often a hold that can recover by itself is retried (WI-151 R9, TASK-053): at most <see cref="MaxAttempts"/> sends in
/// all, waiting 1, 5 and then 15 minutes after each refusal. A data rejection with a reason code starts at the cap, so only
/// a change, a new capability list or the operator sends it again.
/// </summary>
public static class ManagerHoldRetryPolicy
{
    public const int MaxAttempts = 3;

    private static readonly TimeSpan[] Delays = [TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(15)];

    /// <summary>The wait after the <paramref name="attempt"/>th refusal (1-based); the last delay once past the table.</summary>
    public static TimeSpan Delay(int attempt) => Delays[Math.Clamp(attempt, 1, Delays.Length) - 1];
}
