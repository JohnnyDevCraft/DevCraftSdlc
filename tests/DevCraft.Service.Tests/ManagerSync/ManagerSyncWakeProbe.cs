using DevCraft.Core.ManagerSync;
using Microsoft.Extensions.DependencyInjection;

namespace DevCraft.Service.Tests.ManagerSync;

/// <summary>Reads the service's sync wake signal; the loop is off in these tests, so nothing else takes it.</summary>
internal static class ManagerSyncWakeProbe
{
    public static ManagerSyncWakeup Wakeup(ServiceFactory factory) => factory.Services.GetRequiredService<ManagerSyncWakeup>();

    /// <summary>Whether a wake is waiting; takes it.</summary>
    public static async Task<bool> WokenAsync(ServiceFactory factory)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));
        try
        {
            await Wakeup(factory).WaitAsync(timeout.Token);
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }
}
