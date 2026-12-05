using DevCraft.Core.Logging;
using DevCraft.Core.ManagerSync.Api;

namespace DevCraft.Service;

/// <summary>Registers the Manager API client (WI-128 TASK-062). Nothing consumes it until the connection and sync phases.</summary>
public static class ManagerSyncServiceCollectionExtensions
{
    /// <summary>
    /// The named <see cref="ManagerSyncHttpClient.Name"/> client and <see cref="IManagerSyncApi"/>. Each call carries its
    /// own limit (<see cref="ManagerSyncTimeouts"/>: 30 s, 60 s for token calls); the client timeout is a fixed backstop at
    /// the longest of them.
    /// </summary>
    public static IServiceCollection AddManagerSyncApi(this IServiceCollection services)
    {
        // No HttpClient request logging at any level, whatever the filters say: the client logs its own failures without secrets.
        services.AddHttpClient(ManagerSyncHttpClient.Name, client => client.Timeout = ManagerSyncTimeouts.Default.Token)
            .RemoveAllLoggers();
        services.AddSingleton<IManagerSyncApi>(sp => new ManagerSyncApi(
            () => sp.GetRequiredService<IHttpClientFactory>().CreateClient(ManagerSyncHttpClient.Name),
            ManagerSyncTimeouts.Default,
            sp.GetService<IServiceActivityLog>()));
        return services;
    }
}
