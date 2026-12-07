namespace DevCraft.Cli.Settings;

/// <summary>
/// The clock, the sleep and the cancel check a browser sign-in poll uses (Trello TASK-094, DevCraft Manager WI-128
/// TASK-142). A seam so tests pass ten minutes instantly; <see cref="System"/> is the real one, where Esc cancels.
/// </summary>
public sealed class SignInWait(Func<DateTimeOffset> now, Action<TimeSpan> delay, Func<bool> cancelRequested)
{
    public static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(2);

    public static readonly TimeSpan Limit = TimeSpan.FromMinutes(10);

    private DateTimeOffset Now() => now();

    private void Delay(TimeSpan span) => delay(span);

    private bool CancelRequested() => cancelRequested();

    /// <summary>
    /// Waits <see cref="PollInterval"/> and asks <paramref name="poll"/> again until it reports connected or failed, the
    /// operator cancels, or <see cref="Limit"/> passes. The caller prints what each outcome means.
    /// </summary>
    public SignInOutcome PollUntil(Func<SignInPoll> poll)
    {
        DateTimeOffset start = Now();
        while (Now() - start < Limit)
        {
            if (CancelRequested())
            {
                return SignInOutcome.Cancelled;
            }

            Delay(PollInterval);
            switch (poll())
            {
                case SignInPoll.Connected:
                    return SignInOutcome.Connected;
                case SignInPoll.Failed:
                    return SignInOutcome.Failed;
            }
        }

        return SignInOutcome.TimedOut;
    }

    /// <summary>The wall clock, <see cref="Thread.Sleep(TimeSpan)"/>, and Esc on the terminal to cancel.</summary>
    public static SignInWait System() => new(() => DateTimeOffset.UtcNow, Thread.Sleep, EscapePressed);

    private static bool EscapePressed()
    {
        if (Console.IsInputRedirected)
        {
            return false;
        }

        while (Console.KeyAvailable)
        {
            if (Console.ReadKey(intercept: true).Key == ConsoleKey.Escape)
            {
                return true;
            }
        }

        return false;
    }
}
