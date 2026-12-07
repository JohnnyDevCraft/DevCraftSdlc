using DevCraft.Core.Domain.ManagerSync;
using DevCraft.Core.ManagerSync.Api;

namespace DevCraft.Core.ManagerSync.Connection;

/// <summary>
/// The grant of the stored connection, for refreshes after a restart: the effective origin and installation key from the
/// settings, the client ID from the state (or the operator's override) and the token URL stored at Connect (or, for an
/// older connection, from Manager's discovery document; Passport's default route with an override). Only a Connected
/// (or Error) state on the same origin counts.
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

        // The token URL stored at Connect (already validated against this origin) needs no network call (N4, A5). An
        // operator override always wins, as at Connect; a connection made before the URL was stored falls back to discovery.
        if (string.IsNullOrWhiteSpace(settings.ClientIdOverride)
            && !string.IsNullOrEmpty(state.DiscoveredClientId)
            && Uri.TryCreate(state.TokenUrl, UriKind.Absolute, out var storedTokenUrl))
        {
            return new ManagerTokenGrant(new Uri(origin), storedTokenUrl, state.DiscoveredClientId, settings.InstallationKey!.Value);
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
