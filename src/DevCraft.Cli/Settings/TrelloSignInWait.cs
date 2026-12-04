namespace DevCraft.Cli.Settings;

/// <summary>
/// The clock, the sleep and the cancel check the Trello sign-in poll uses (TASK-094). A seam so tests pass ten minutes
/// instantly; <see cref="System"/> is the real one, where Esc cancels.
/// </summary>
public sealed class TrelloSignInWait(Func<DateTimeOffset> now, Action<TimeSpan> delay, Func<bool> cancelRequested)
{
    public static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(2);

    public static readonly TimeSpan Limit = TimeSpan.FromMinutes(10);

    public DateTimeOffset Now() => now();

    public void Delay(TimeSpan span) => delay(span);

    public bool CancelRequested() => cancelRequested();

    /// <summary>The wall clock, <see cref="Thread.Sleep(TimeSpan)"/>, and Esc on the terminal to cancel.</summary>
    public static TrelloSignInWait System() => new(() => DateTimeOffset.UtcNow, Thread.Sleep, EscapePressed);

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
