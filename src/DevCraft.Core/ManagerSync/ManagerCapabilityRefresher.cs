using DevCraft.Core.ManagerSync.Api;
using DevCraft.Core.ManagerSync.Connection;

namespace DevCraft.Core.ManagerSync;

/// <summary>
/// Re-reads Manager's discovery document while connected, at most once per <see cref="Interval"/> (TASK-106, A5), so a
/// Manager that starts publishing <c>safe-full-sync</c> is noticed without a reconnect. The document is validated as at
/// Connect (TASK-070). Only <c>capabilities</c> and <c>protocol_version</c> are updated, and only when the document is
/// valid and names the client in use; otherwise the stored values stay and a warning is shown in status. The client is
/// never switched mid-grant. A server used with a manual client ID that does not publish discovery (404) has no
/// capabilities. Every attempt counts towards the hourly limit, failed or not, because the endpoint is throttled. When the
/// capability list itself changes, data rejections and 413 holds are released, because Manager may now accept them
/// (WI-151 TASK-053).
/// </summary>
public sealed class ManagerCapabilityRefresher(
    IManagerSyncApi api,
    ManagerSyncStateStore stateStore,
    IManagerSyncNotifier notifier,
    IClock clock,
    ManagerSyncRecordStore? records = null)
{
    public static readonly TimeSpan Interval = TimeSpan.FromHours(1);

    /// <summary>Refreshes when due and returns the capabilities to use for this cycle.</summary>
    public async Task<IReadOnlyList<string>> RefreshIfDueAsync(string origin, string? clientIdOverride, CancellationToken cancellationToken = default)
    {
        var state = await stateStore.GetAsync(cancellationToken);
        var stored = ManagerSyncCapabilities.Parse(state.Capabilities);
        var now = clock.UtcNow;
        if (state.LastCapabilityCheckAt is { } last && now >= last && now - last < Interval)
        {
            return stored;
        }

        var hasOverride = !string.IsNullOrWhiteSpace(clientIdOverride);
        var clientInUse = hasOverride ? clientIdOverride!.Trim() : state.DiscoveredClientId;
        var check = await CheckAsync(origin, hasOverride, clientInUse, cancellationToken);

        var changed = false;
        var capabilitiesChanged = false;
        await stateStore.UpdateAsync(s =>
        {
            if (!string.Equals(s.Origin, origin, StringComparison.Ordinal))
            {
                return;
            }

            var before = (s.Capabilities, s.ProtocolVersion, s.CapabilityWarning);
            s.LastCapabilityCheckAt = now;
            if (check.Capabilities is not null)
            {
                s.Capabilities = ManagerSyncCapabilities.Serialize(check.Capabilities);
                s.ProtocolVersion = check.ProtocolVersion ?? s.ProtocolVersion;
                s.CapabilityWarning = null;
            }
            else
            {
                s.CapabilityWarning = check.Warning;
            }

            changed = before != (s.Capabilities, s.ProtocolVersion, s.CapabilityWarning);
            capabilitiesChanged = before.Capabilities is not null
                && !ManagerSyncCapabilities.Parse(before.Capabilities).Order(StringComparer.Ordinal)
                    .SequenceEqual(ManagerSyncCapabilities.Parse(s.Capabilities).Order(StringComparer.Ordinal), StringComparer.Ordinal);
        }, cancellationToken);

        if (capabilitiesChanged && records is not null)
        {
            await records.ReleaseDataHoldsAsync(cancellationToken);
        }

        if (changed)
        {
            notifier.Changed();
        }

        return check.Capabilities ?? stored;
    }

    private async Task<Check> CheckAsync(string origin, bool hasOverride, string? clientInUse, CancellationToken cancellationToken)
    {
        var discovery = await api.GetDiscoveryAsync(new Uri(origin), cancellationToken);
        if (!discovery.Succeeded)
        {
            var notPublished = discovery.Error!.Kind is ManagerSyncErrorKind.DesktopClientNotConfigured or ManagerSyncErrorKind.NotFound;
            if (notPublished && hasOverride)
            {
                return new Check([], null, null);
            }

            return notPublished
                ? Keep("This Manager no longer publishes its desktop client; the stored capabilities are kept.")
                : Keep($"Manager capabilities could not be refreshed: {discovery.Error.Message}");
        }

        var validated = ManagerDiscoveryValidator.Validate(discovery.Value!, origin, ManagerOriginRules.LoopbackHttpFromEnvironment());
        if (!validated.Ok)
        {
            return Keep($"The Manager discovery document is not valid, so the stored capabilities are kept: {validated.Error}");
        }

        var endpoints = validated.Endpoints!;
        if (clientInUse is not null && !string.Equals(endpoints.ClientId, clientInUse, StringComparison.Ordinal))
        {
            return Keep("Manager now publishes a different desktop client ID; the stored capabilities are kept. Disconnect and connect again to use it.");
        }

        return new Check(endpoints.Capabilities, endpoints.ProtocolVersion, null);
    }

    private static Check Keep(string warning) => new(null, null, warning);

    /// <summary>New capabilities to store (null keeps the stored ones), the protocol version, or the warning to show.</summary>
    private sealed record Check(IReadOnlyList<string>? Capabilities, string? ProtocolVersion, string? Warning);
}
