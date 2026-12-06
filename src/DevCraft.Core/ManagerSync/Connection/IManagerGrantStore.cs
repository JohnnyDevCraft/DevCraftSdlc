namespace DevCraft.Core.ManagerSync.Connection;

/// <summary>Where <see cref="ManagerTokenManager"/> learns the current grant after a restart and records a revoked one.</summary>
public interface IManagerGrantStore
{
    /// <summary>
    /// The grant of the current connection. Throws <see cref="ManagerSyncTokenException"/>: ReconnectRequired when not
    /// connected, ServerFailure when Manager's sign-in details cannot be read right now.
    /// </summary>
    Task<ManagerTokenGrant> LoadAsync(CancellationToken cancellationToken);

    /// <summary>The refresh token was refused: stop sync and ask the operator to connect again (R13).</summary>
    Task MarkReconnectRequiredAsync(string reason, CancellationToken cancellationToken);
}
