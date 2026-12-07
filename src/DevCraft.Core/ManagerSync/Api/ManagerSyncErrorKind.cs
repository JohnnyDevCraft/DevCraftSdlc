namespace DevCraft.Core.ManagerSync.Api;

/// <summary>What went wrong on a Manager call (TASK-061). Manager has no error codes, so 400/403/404 are told apart by message text.</summary>
public enum ManagerSyncErrorKind
{
    /// <summary>401: missing, bad or expired access token.</summary>
    Unauthenticated,

    /// <summary>403 "Invalid scope(s) provided.": the token lacks <c>sync</c>.</summary>
    ScopeMissing,

    /// <summary>400 "The X-Installation-Key header is required."</summary>
    InstallationKeyMissing,

    /// <summary>404 "Unknown installation.": key unknown or installation deleted.</summary>
    UnknownInstallation,

    /// <summary>403 "This token is not authorized for the installation.": no live grant (also after our own disconnect).</summary>
    NotAuthorizedForInstallation,

    /// <summary>403 "The installation has been disconnected."</summary>
    Disconnected,

    /// <summary>403 "The installation is disabled."</summary>
    Disabled,

    /// <summary>403 "This installation key is registered to another account."</summary>
    OwnedByOtherAccount,

    /// <summary>409: finished session or a batch number reused with different content.</summary>
    Conflict,

    /// <summary>409 "Source epoch changed for [type]; ...": a full synchronization is required.</summary>
    EpochConflict,

    /// <summary>422 with <c>{message, errors}</c>.</summary>
    Validation,

    /// <summary>413 from the web server or PHP.</summary>
    PayloadTooLarge,

    /// <summary>5xx on any route, a timeout, an unreachable server or an unreadable success body. Back off; never a revoked grant (R13).</summary>
    ServerFailure,

    /// <summary>404 for a session or directive that does not belong to this installation.</summary>
    NotFound,

    /// <summary>404 "Desktop client is not configured." from discovery.</summary>
    DesktopClientNotConfigured,

    /// <summary>429: throttled (the token and discovery endpoints are rate limited).</summary>
    RateLimited,

    /// <summary>OAuth <c>invalid_grant</c> from the token endpoint: the code or refresh token is no longer valid (R13).</summary>
    InvalidGrant,

    /// <summary>
    /// OAuth <c>invalid_client</c> from the token endpoint: the desktop client itself is gone, so the grant is treated as
    /// revoked (the documented exception to R13). Any other token endpoint 4xx is a <see cref="ServerFailure"/>.
    /// </summary>
    OAuthRejected,

    /// <summary>Any other 4xx this client does not recognise.</summary>
    Unexpected,

    /// <summary>
    /// Not a Manager answer: no usable sign-in is left (never connected, refresh token refused, or protected storage
    /// unavailable). Sync stops until the operator connects again (R13). Raised by token management, not by the client.
    /// </summary>
    ReconnectRequired,
}
