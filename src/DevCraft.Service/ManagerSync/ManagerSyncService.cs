using DevCraft.Core.ManagerSync;

namespace DevCraft.Service.ManagerSync;

/// <summary>
/// Hosts the Manager sync loop (WI-128 TASK-104, R5, R13) so sync runs with the UI closed. Off when
/// <c>DEVCRAFT_DISABLE_LOOP=1</c>, like the other background loops. The loop itself is <see cref="ManagerSyncLoop"/>.
/// </summary>
public sealed class ManagerSyncService(ManagerSyncLoop loop) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (Environment.GetEnvironmentVariable("DEVCRAFT_DISABLE_LOOP") == "1")
        {
            return;
        }

        try
        {
            await loop.RunAsync(stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }
}
