namespace DevCraft.Core.ManagerSync.Api;

/// <summary>
/// Who is calling which Manager: the Manager origin (for example <c>https://manager.example.com</c>), the current access
/// token and this installation's key. Token management supplies a fresh context per call; the client never stores one.
/// </summary>
public sealed record ManagerSyncCallContext(Uri Origin, string AccessToken, Guid InstallationKey)
{
    /// <summary>Never prints the access token.</summary>
    public override string ToString() => $"ManagerSyncCallContext {{ Origin = {Origin}, InstallationKey = {InstallationKey:D} }}";
}
