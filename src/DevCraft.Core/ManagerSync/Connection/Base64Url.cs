namespace DevCraft.Core.ManagerSync.Connection;

/// <summary>Base64url without padding (RFC 4648 section 5), as PKCE and OAuth state use it.</summary>
internal static class Base64Url
{
    public static string Encode(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
