using DevCraft.Core.Logging;
using DevCraft.Core.ManagerSync;
using DevCraft.Core.ManagerSync.Api;
using DevCraft.Core.ManagerSync.Connection;
using DevCraft.Core.ManagerSync.Directives;
using DevCraft.Service.ManagerSync;
using DevCraft.Service.ManagerSync.Directives;
using Microsoft.Extensions.DependencyInjection.Extensions;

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
        // Redirects are never followed (N6): a 307/308 on the token endpoint would re-POST the refresh token or verifier to
        // the redirect target, past the same-origin check on the discovered URLs. A 3xx is an ordinary failure instead.
        services.AddHttpClient(ManagerSyncHttpClient.Name, client => client.Timeout = ManagerSyncTimeouts.Default.Token)
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false })
            .RemoveAllLoggers();
        services.AddSingleton<IManagerSyncApi>(sp => new ManagerSyncApi(
            () => sp.GetRequiredService<IHttpClientFactory>().CreateClient(ManagerSyncHttpClient.Name),
            ManagerSyncTimeouts.Default,
            sp.GetService<IServiceActivityLog>()));
        return services;
    }

    /// <summary>
    /// Connect, Disconnect and token management (WI-128 Phase 7): the loopback callback listener on 127.0.0.1:53682, the
    /// token manager (also the <see cref="IManagerAccessTokenProvider"/> for the sync engine) and the connection service.
    /// </summary>
    public static IServiceCollection AddManagerSyncConnection(this IServiceCollection services)
    {
        services.AddSingleton<IManagerCallbackListener>(_ => new KestrelManagerCallbackListener());
        services.AddSingleton<IManagerSyncNotifier, EventHubManagerSyncNotifier>();
        services.AddSingleton<OAuthStateStore>();
        services.AddSingleton<ManagerSyncStateStore>();
        services.AddSingleton<IManagerGrantStore, ManagerSyncGrantStore>();
        services.AddSingleton<ManagerTokenManager>();
        services.AddSingleton<IManagerAccessTokenProvider>(sp => sp.GetRequiredService<ManagerTokenManager>());
        services.AddSingleton(_ =>
        {
            var version = ManagerSyncClientInfo.Clean(System.Reflection.CustomAttributeExtensions
                .GetCustomAttribute<System.Reflection.AssemblyInformationalVersionAttribute>(typeof(Program).Assembly)?.InformationalVersion);
            return new ManagerSyncClientInfo(version, version);
        });
        services.AddSingleton<ManagerConnectionService>();
        return services;
    }

    /// <summary>
    /// The sync engine and its background loop (WI-128 Phase 9): change scan, outbox, batches, sessions, the cycle, the
    /// wake signal (Sync Now, settings save, Connect, Reconcile) and <see cref="ManagerSyncService"/>. The directive step
    /// defaults to <see cref="NoOpManagerDirectiveProcessor"/> until Phase 10 registers its executor.
    /// </summary>
    public static IServiceCollection AddManagerSyncEngine(this IServiceCollection services)
    {
        services.AddSingleton<ManagerSyncMapper>();
        services.AddSingleton(sp => new ManagerEpochMarkerFile(sp.GetRequiredService<ServiceEnvironment>().DataFolder));
        services.AddSingleton<ManagerChangeScanner>();
        services.AddSingleton<ManagerSyncRecordStore>();
        services.AddSingleton<ManagerOutbox>();
        services.AddSingleton(_ => new ManagerBatchBuilder());
        services.AddSingleton<ManagerBatchFailureTracker>();
        services.AddSingleton<ManagerSessionRunner>();
        services.AddSingleton<ManagerCoverageCheck>();
        services.AddSingleton<ManagerSyncPusher>();
        services.AddSingleton(sp => new ManagerEpochGuard(
            sp.GetRequiredService<Microsoft.EntityFrameworkCore.IDbContextFactory<DevCraft.Core.Data.DevCraftDbContext>>(),
            sp.GetRequiredService<ServiceEnvironment>().DataFolder,
            sp.GetRequiredService<DevCraft.Core.IClock>()));
        services.AddSingleton<ManagerSyncActivityCounter>();
        services.AddSingleton<ManagerCapabilityRefresher>();
        services.AddSingleton<ManagerHoldRetry>();
        services.AddSingleton<ManagerResend>();
        services.AddSingleton<ManagerInventoryReader>();
        services.AddSingleton<ManagerHeldRecordQuery>();
        services.AddSingleton<ManagerCompletenessReader>();
        services.TryAddSingleton<IManagerDirectiveProcessor, NoOpManagerDirectiveProcessor>();
        services.AddSingleton<IManagerSyncCycle, ManagerSyncCycle>();
        services.AddSingleton<ManagerSyncWakeup>();
        services.AddSingleton<IManagerSyncDelay, ManagerSyncDelay>();
        services.AddSingleton(_ => new ManagerSyncBackoff());
        services.AddSingleton<ManagerSyncLoop>();
        services.AddHostedService<ManagerSyncService>();
        return services;
    }

    /// <summary>
    /// The directive step (WI-128 Phase 10): the journal, the pre-checks, the per-type rules and
    /// <see cref="ManagerDirectiveExecutor"/> as the <see cref="IManagerDirectiveProcessor"/>. Any processor registered
    /// before this call (the no-op placeholder) is removed, so call it after the sync loop's registrations.
    /// The scanner and mapper are shared with the sync engine and added only when missing.
    /// </summary>
    public static IServiceCollection AddManagerDirectives(this IServiceCollection services)
    {
        services.TryAddSingleton<ManagerSyncMapper>();
        services.TryAddSingleton<ManagerChangeScanner>();
        services.TryAddSingleton<IManagerDirectiveJournal, ManagerDirectiveJournal>();
        services.TryAddSingleton<ManagerDirectivePreCheck>();
        services.TryAddSingleton<ManagerDirectiveRules>();
        services.RemoveAll<IManagerDirectiveProcessor>();
        services.AddSingleton<IManagerDirectiveProcessor, ManagerDirectiveExecutor>();
        return services;
    }
}
