namespace DevCraft.Core.Tests.ManagerSync;

/// <summary>Waits (briefly, in real time) for something a background loop does.</summary>
internal static class ManagerSyncEventually
{
    public static async Task TrueAsync(Func<bool> condition, string because, int timeoutMilliseconds = 10_000)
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
}
