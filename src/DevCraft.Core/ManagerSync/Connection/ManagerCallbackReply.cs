namespace DevCraft.Core.ManagerSync.Connection;

/// <summary>What the callback listener answers the browser.</summary>
public enum ManagerCallbackReply
{
    /// <summary>The state matched and the sign-in completed.</summary>
    Completed,

    /// <summary>The state matched but the sign-in failed (refused, exchange or register failed).</summary>
    Failed,

    /// <summary>Missing or unknown state: refused, nothing exchanged.</summary>
    WrongState,

    /// <summary>The matching callback was already handled; only one is accepted.</summary>
    AlreadyHandled,
}
