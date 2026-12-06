namespace DevCraft.Core.ManagerSync;

/// <summary>
/// Hands the sync engine a Manager access token (R12). The access token lives in memory only; refreshes are serialized,
/// and the rotated refresh token is saved before the new access token is returned.
/// </summary>
public interface IManagerAccessTokenProvider
{
    /// <summary>
    /// Returns a valid access token, refreshing first if within 5 minutes of expiry. Throws
    /// <see cref="ManagerSyncTokenException"/> (Kind = ReconnectRequired or ServerFailure) when none can be had.
    /// </summary>
    Task<string> GetAccessTokenAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Called after a 401 on an authenticated call: forces one serialized refresh and returns the new token (same
    /// exception rules). Callers that hit the same 401 together share one refresh.
    /// </summary>
    Task<string> RefreshAfterUnauthorizedAsync(CancellationToken cancellationToken);
}
