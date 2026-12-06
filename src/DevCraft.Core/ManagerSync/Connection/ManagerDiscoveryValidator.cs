using DevCraft.Core.ManagerSync.Api;

namespace DevCraft.Core.ManagerSync.Connection;

/// <summary>
/// Decides which OAuth client to sign in with (TASK-070, R4, A13). A discovery document is trusted only when its
/// authorize and token URLs are HTTPS on the configured origin (plain HTTP to loopback only with the test switch, as in
/// <see cref="ManagerOriginRules"/>), the redirect is exactly <see cref="ManagerOAuthDefaults.RedirectUri"/> and the scopes
/// include <c>sync</c>. An operator-entered client ID skips discovery and uses Passport's default routes.
/// </summary>
public static class ManagerDiscoveryValidator
{
    /// <summary>The endpoints for <paramref name="origin"/>: the override when set, otherwise the validated discovery document.</summary>
    public static async Task<ManagerDiscoveryCheck> ResolveAsync(
        IManagerSyncApi api, string origin, string? clientIdOverride, ManagerLoopbackHttp loopbackHttp, CancellationToken cancellationToken = default)
    {
        if (!string.IsNullOrWhiteSpace(clientIdOverride))
        {
            return ForOverride(clientIdOverride.Trim(), origin);
        }

        var discovery = await api.GetDiscoveryAsync(new Uri(origin), cancellationToken);
        if (discovery.Succeeded)
        {
            return Validate(discovery.Value!, origin, loopbackHttp);
        }

        return discovery.Error!.Kind is ManagerSyncErrorKind.DesktopClientNotConfigured or ManagerSyncErrorKind.NotFound
            ? ManagerDiscoveryCheck.Refuse(ManagerOAuthDefaults.NotPublishedMessage)
            : ManagerDiscoveryCheck.Refuse($"The Manager sign-in details could not be read: {discovery.Error.Message}");
    }

    /// <summary>An operator-entered client ID: Passport's default routes on the origin and no capabilities (A13).</summary>
    public static ManagerDiscoveryCheck ForOverride(string clientId, string origin) =>
        ManagerDiscoveryCheck.Accept(new ManagerOAuthEndpoints(
            clientId,
            new Uri(origin + ManagerOAuthDefaults.PassportAuthorizePath),
            new Uri(origin + ManagerOAuthDefaults.PassportTokenPath),
            [],
            null,
            Discovered: false));

    public static ManagerDiscoveryCheck Validate(ManagerSyncDiscovery document, string origin, ManagerLoopbackHttp loopbackHttp)
    {
        if (string.IsNullOrWhiteSpace(document.ClientId))
        {
            return ManagerDiscoveryCheck.Refuse("The Manager's desktop client has no client ID.");
        }

        var authorize = OnOrigin(document.AuthorizeUrl, origin, loopbackHttp);
        if (authorize is null)
        {
            return ManagerDiscoveryCheck.Refuse("The Manager's authorize URL is not an HTTPS address on the configured Manager.");
        }

        var token = OnOrigin(document.TokenUrl, origin, loopbackHttp);
        if (token is null)
        {
            return ManagerDiscoveryCheck.Refuse("The Manager's token URL is not an HTTPS address on the configured Manager.");
        }

        if (!HasExactRedirect(document))
        {
            return ManagerDiscoveryCheck.Refuse($"The Manager's desktop client must use the redirect {ManagerOAuthDefaults.RedirectUri}.");
        }

        if (!HasSyncScope(document))
        {
            return ManagerDiscoveryCheck.Refuse("The Manager's desktop client does not offer the sync scope.");
        }

        return ManagerDiscoveryCheck.Accept(new ManagerOAuthEndpoints(
            document.ClientId.Trim(),
            authorize,
            token,
            document.Capabilities?.Where(c => !string.IsNullOrWhiteSpace(c)).ToList() ?? [],
            string.IsNullOrWhiteSpace(document.ProtocolVersion) ? null : document.ProtocolVersion,
            Discovered: true));
    }

    private static bool HasExactRedirect(ManagerSyncDiscovery document) =>
        string.Equals(document.RedirectUri, ManagerOAuthDefaults.RedirectUri, StringComparison.Ordinal);

    private static bool HasSyncScope(ManagerSyncDiscovery document) =>
        document.Scopes?.Contains(ManagerOAuthDefaults.Scope, StringComparer.Ordinal) == true;

    /// <summary>The URL when it passes the origin rule and sits on the same scheme, host, port and path prefix as <paramref name="origin"/>.</summary>
    private static Uri? OnOrigin(string? url, string origin, ManagerLoopbackHttp loopbackHttp)
    {
        if (string.IsNullOrWhiteSpace(url) || !ManagerOriginRules.Normalize(url, loopbackHttp).Ok
            || !Uri.TryCreate(url, UriKind.Absolute, out var candidate) || !Uri.TryCreate(origin, UriKind.Absolute, out var expected))
        {
            return null;
        }

        var sameAuthority = candidate.Scheme == expected.Scheme
                            && string.Equals(candidate.Host, expected.Host, StringComparison.OrdinalIgnoreCase)
                            && candidate.Port == expected.Port;
        var basePath = expected.AbsolutePath.TrimEnd('/') + "/";
        return sameAuthority && candidate.AbsolutePath.StartsWith(basePath, StringComparison.Ordinal) ? candidate : null;
    }
}
