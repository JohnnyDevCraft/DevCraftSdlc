using DevCraft.Core.Domain.ManagerSync;
using DevCraft.Core.ManagerSync.Api;

namespace DevCraft.Core.ManagerSync.Connection;

/// <summary>
/// The grant of the stored connection, for refreshes after a restart: the effective origin and installation key from the
/// settings, the client ID from the state (or the operator's override) and the token URL from Manager's discovery
/// document (or Passport's default route with an override). Only a Connected (or Error) state on the same origin counts.
/// </summary>
public sealed class ManagerSyncGrantStore(
    ManagerSyncSettingsStore settingsStore,
    ManagerSyncStateStore stateStore,
    IManagerSyncApi api,
    IManagerSyncNotifier notifier,
    IClock clock) : IManagerGrantStore
{
    public async Task<ManagerTokenGrant> LoadAsync(CancellationToken cancellationToken)
    {
        var settings = await settingsStore.GetAsync(cancellationToken);
        var state = await stateStore.GetAsync(cancellationToken);
        var origin = ManagerSyncSettingsStore.EffectiveOrigin(settings);
        if (state.ConnectionStatus is not (ManagerSyncConnectionStatus.Connected or ManagerSyncConnectionStatus.Error)
            || !string.Equals(state.Origin, origin, StringComparison.Ordinal))
        {
            throw new ManagerSyncTokenException(ManagerSyncErrorKind.ReconnectRequired, "DevCraft is not connected to Manager. Select Connect.");
        }

        var check = await ManagerDiscoveryValidator.ResolveAsync(
            api, origin, settings.ClientIdOverride, ManagerOriginRules.LoopbackHttpFromEnvironment(), cancellationToken);
        if (!check.Ok)
        {
            throw new ManagerSyncTokenException(ManagerSyncErrorKind.ServerFailure, check.Error!);
        }

        var endpoints = check.Endpoints!;
        var clientId = endpoints.Discovered ? state.DiscoveredClientId ?? endpoints.ClientId : endpoints.ClientId;
        return new ManagerTokenGrant(new Uri(origin), endpoints.TokenUrl, clientId, settings.InstallationKey!.Value);
    }

    public async Task MarkReconnectRequiredAsync(string reason, CancellationToken cancellationToken)
    {
        await stateStore.UpdateAsync(state =>
        {
            state.ConnectionStatus = ManagerSyncConnectionStatus.ReconnectRequired;
            state.LastError = reason;
            state.LastErrorAt = clock.UtcNow;
            state.NextAttemptAt = null;
        }, cancellationToken);
        notifier.Changed();
    }
}
