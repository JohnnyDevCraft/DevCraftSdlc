namespace DevCraft.Core.ManagerSync;

/// <summary>
/// Supplies the Manager access token for sync calls (implemented by the connection phase's token manager). Both methods
/// throw <see cref="ManagerSyncTokenException"/> when no usable token can be had.
/// </summary>
public interface IManagerAccessTokenProvider
{
    /// <summary>The current access token, refreshed first when it is close to expiry.</summary>
    Task<string> GetAccessTokenAsync(CancellationToken cancellationToken);

    /// <summary>A new access token after Manager answered 401 to the current one.</summary>
    Task<string> RefreshAfterUnauthorizedAsync(CancellationToken cancellationToken);
}
