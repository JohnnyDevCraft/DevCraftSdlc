namespace DevCraft.Core.ManagerSync.Api;

/// <summary>An <c>authorization_code</c> grant with PKCE: the code from the loopback callback, the verifier and the same redirect URI.</summary>
public sealed record ManagerSyncCodeExchange(Uri TokenUrl, string ClientId, string Code, string CodeVerifier, string RedirectUri)
{
    /// <summary>Never prints the code or the verifier.</summary>
    public override string ToString() => $"ManagerSyncCodeExchange {{ TokenUrl = {TokenUrl}, ClientId = {ClientId} }}";
}
