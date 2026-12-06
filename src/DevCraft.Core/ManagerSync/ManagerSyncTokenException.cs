using DevCraft.Core.ManagerSync.Api;

namespace DevCraft.Core.ManagerSync;

/// <summary>No access token could be had; <see cref="Kind"/> says why (for example <see cref="ManagerSyncErrorKind.InvalidGrant"/>, R13).</summary>
public sealed class ManagerSyncTokenException : Exception
{
    public ManagerSyncTokenException(ManagerSyncErrorKind kind, string message)
        : base(message)
    {
        Kind = kind;
    }

    public ManagerSyncErrorKind Kind { get; }
}
