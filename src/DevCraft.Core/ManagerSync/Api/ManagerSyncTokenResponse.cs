using System.Text.Json.Serialization;

namespace DevCraft.Core.ManagerSync.Api;

/// <summary>Passport's token response. Passport rotates refresh tokens, so <see cref="RefreshToken"/> replaces the stored one.</summary>
public sealed record ManagerSyncTokenResponse(
    [property: JsonPropertyName("token_type")] string TokenType,
    [property: JsonPropertyName("expires_in")] int ExpiresIn,
    [property: JsonPropertyName("access_token")] string AccessToken,
    [property: JsonPropertyName("refresh_token")] string? RefreshToken)
{
    /// <summary>Never prints either token.</summary>
    public override string ToString() => $"ManagerSyncTokenResponse {{ TokenType = {TokenType}, ExpiresIn = {ExpiresIn} }}";
}
