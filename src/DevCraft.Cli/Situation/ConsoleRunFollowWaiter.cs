namespace DevCraft.Cli.Situation;

/// <summary>Waits on the terminal, returning early with false when the operator presses Esc.</summary>
public sealed class ConsoleRunFollowWaiter : IRunFollowWaiter
{
    private static readonly TimeSpan Tick = TimeSpan.FromMilliseconds(100);

    public bool Wait(TimeSpan interval)
    {
        DateTime until = DateTime.UtcNow + interval;
        while (DateTime.UtcNow < until)
        {
            if (!Console.IsInputRedirected && Console.KeyAvailable && Console.ReadKey(intercept: true).Key == ConsoleKey.Escape)
            {
                return false;
            }

            Thread.Sleep(Tick);
        }

        return true;
    }
}
