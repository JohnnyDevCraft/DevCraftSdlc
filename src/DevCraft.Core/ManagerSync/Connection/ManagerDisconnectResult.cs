namespace DevCraft.Core.ManagerSync.Connection;

/// <summary>
/// The outcome of Disconnect (R14). <see cref="Error"/> is set only when the stored sign-in could not be removed from
/// protected storage; <see cref="Warning"/> says why Manager was not told.
/// </summary>
public sealed record ManagerDisconnectResult(bool ManagerNotified, string? Warning, string? Error)
{
    public bool Ok => Error is null;
}
