namespace DevCraft.Core.Domain.ManagerSync;

/// <summary>Where the link to DevCraft Manager stands, as stored for the status view (R5, R13). Stored as text.</summary>
public enum ManagerSyncConnectionStatus
{
    /// <summary>Never connected, disconnected by the operator, or reset by an origin change (R3).</summary>
    NotConnected,

    /// <summary>A sign-in was started and the browser callback has not arrived yet.</summary>
    Connecting,

    Connected,

    /// <summary>The refresh token was refused (<c>invalid_grant</c> or another OAuth refusal); the operator must connect again (R13).</summary>
    ReconnectRequired,

    /// <summary>Manager reports the installation disconnected; no cycles run until the operator acts (R13).</summary>
    Disconnected,

    /// <summary>Manager reports the installation disabled; no cycles run until the operator acts (R13).</summary>
    Disabled,

    /// <summary>The last cycle failed for another reason; see the last error and the next attempt.</summary>
    Error,
}
