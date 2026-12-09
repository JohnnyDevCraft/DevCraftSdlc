namespace DevCraft.Core.Tests.ManagerSync;

/// <summary>
/// Waits, in real time, for something a background loop does. The timeout is only a ceiling: the wait ends as soon as the
/// condition holds. It is 30 s because a loaded Windows CI runner once took over 10 s to finish a loop's first cycle.
/// </summary>
internal static class ManagerSyncEventually
{
    public static async Task TrueAsync(Func<bool> condition, string because, int timeoutMilliseconds = 30_000)
    {
        var until = DateTime.UtcNow.AddMilliseconds(timeoutMilliseconds);
        while (!condition())
        {
            if (DateTime.UtcNow > until)
            {
                Assert.Fail($"Timed out: {because}.");
            }

            await Task.Delay(10);
        }
    }

    /// <summary>Waits for an asynchronous condition, such as state the cycle persists after the API call returns.</summary>
    public static async Task TrueAsync(Func<Task<bool>> condition, string because, int timeoutMilliseconds = 30_000)
    {
        var until = DateTime.UtcNow.AddMilliseconds(timeoutMilliseconds);
        while (!await condition())
        {
            if (DateTime.UtcNow > until)
            {
                Assert.Fail($"Timed out: {because}.");
            }

            await Task.Delay(10);
        }
    }
}
