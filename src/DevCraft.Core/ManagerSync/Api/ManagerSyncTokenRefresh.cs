namespace DevCraft.Core.ManagerSync.Api;

/// <summary>A <c>refresh_token</c> grant for the public desktop client, asking for the <c>sync</c> scope again.</summary>
public sealed record ManagerSyncTokenRefresh(Uri TokenUrl, string ClientId, string RefreshToken, string Scope = "sync")
{
    /// <summary>Never prints the refresh token.</summary>
    public override string ToString() => $"ManagerSyncTokenRefresh {{ TokenUrl = {TokenUrl}, ClientId = {ClientId}, Scope = {Scope} }}";
}
