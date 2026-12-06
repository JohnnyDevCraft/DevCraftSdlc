namespace DevCraft.Core.ManagerSync.Api;

/// <summary>
/// The one table of Manager message texts this client matches (Research T1). Manager has no machine-readable error
/// codes, so these strings are the contract; they come from <c>EnsureInstallationBound</c>,
/// <c>InstallationController</c>, <c>SyncService</c>, Passport and <c>DesktopClientController</c>.
/// </summary>
public static class ManagerSyncErrorMessages
{
    public const string ScopeMissing = "Invalid scope(s) provided.";
    public const string InstallationKeyMissing = "The X-Installation-Key header is required.";
    public const string UnknownInstallation = "Unknown installation.";
    public const string NotAuthorizedForInstallation = "This token is not authorized for the installation.";
    public const string Disconnected = "The installation has been disconnected.";
    public const string Disabled = "The installation is disabled.";
    public const string OwnedByOtherAccount = "This installation key is registered to another account.";
    public const string DesktopClientNotConfigured = "Desktop client is not configured.";

    /// <summary>409 prefix of <c>Source epoch changed for [type]; a full synchronization is required.</c></summary>
    public const string EpochChangedPrefix = "Source epoch changed for [";

    /// <summary>OAuth error code that means the code or refresh token is no longer valid.</summary>
    public const string InvalidGrant = "invalid_grant";

    /// <summary>OAuth error code that means Manager no longer knows the desktop client (treated as a revoked grant).</summary>
    public const string InvalidClient = "invalid_client";

    /// <summary>Exact message (status, text) to kind. Matched only for 400, 403 and 404.</summary>
    public static readonly IReadOnlyDictionary<(int Status, string Message), ManagerSyncErrorKind> ByMessage =
        new Dictionary<(int, string), ManagerSyncErrorKind>
        {
            [(403, ScopeMissing)] = ManagerSyncErrorKind.ScopeMissing,
            [(400, InstallationKeyMissing)] = ManagerSyncErrorKind.InstallationKeyMissing,
            [(404, UnknownInstallation)] = ManagerSyncErrorKind.UnknownInstallation,
            [(403, NotAuthorizedForInstallation)] = ManagerSyncErrorKind.NotAuthorizedForInstallation,
            [(403, Disconnected)] = ManagerSyncErrorKind.Disconnected,
            [(403, Disabled)] = ManagerSyncErrorKind.Disabled,
            [(403, OwnedByOtherAccount)] = ManagerSyncErrorKind.OwnedByOtherAccount,
            [(404, DesktopClientNotConfigured)] = ManagerSyncErrorKind.DesktopClientNotConfigured,
        };

    /// <summary>Fixed, secret-free messages for kinds whose server text is not shown (5xx, 413, token calls).</summary>
    public static string Fixed(ManagerSyncErrorKind kind, int status) => kind switch
    {
        ManagerSyncErrorKind.ServerFailure => $"Manager failed with HTTP {status}; sync will retry later.",
        ManagerSyncErrorKind.PayloadTooLarge => "Manager refused the request as too large (HTTP 413).",
        ManagerSyncErrorKind.RateLimited => "Manager is throttling requests (HTTP 429); sync will retry later.",
        ManagerSyncErrorKind.InvalidGrant => "Manager no longer accepts this sign-in; reconnect to Manager.",
        ManagerSyncErrorKind.OAuthRejected => $"Manager's token endpoint refused the request (HTTP {status}).",
        ManagerSyncErrorKind.Unauthenticated => "Manager did not accept the access token.",
        _ => $"Manager answered HTTP {status}.",
    };
}
