using DevCraft.Core.ManagerSync.Api;

namespace DevCraft.Core.ManagerSync;

/// <summary>
/// No access token could be had. <see cref="Kind"/> is <see cref="ManagerSyncErrorKind.ReconnectRequired"/> (the grant
/// is gone; stop and ask the operator to connect again) or <see cref="ManagerSyncErrorKind.ServerFailure"/> (back off and
/// try later; never a revoked grant, R13). The message is plain and holds no token, code or server text.
/// </summary>
public sealed class ManagerSyncTokenException(ManagerSyncErrorKind kind, string message) : Exception(message)
{
    public ManagerSyncErrorKind Kind { get; } = kind;
}
