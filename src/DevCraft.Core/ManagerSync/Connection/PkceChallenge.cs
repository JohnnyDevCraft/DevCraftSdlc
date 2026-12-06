using System.Security.Cryptography;
using System.Text;

namespace DevCraft.Core.ManagerSync.Connection;

/// <summary>A PKCE pair (RFC 7636): a 43-character base64url verifier from 32 random bytes and its S256 challenge.</summary>
public sealed class PkceChallenge
{
    public const string Method = "S256";

    private PkceChallenge(string verifier)
    {
        Verifier = verifier;
        Challenge = Base64Url.Encode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
    }

    public string Verifier { get; }

    public string Challenge { get; }

    public static PkceChallenge Create() => new(Base64Url.Encode(RandomNumberGenerator.GetBytes(32)));

    /// <summary>For the RFC 7636 test vector.</summary>
    public static PkceChallenge FromVerifier(string verifier) => new(verifier);

    /// <summary>Never prints the verifier.</summary>
    public override string ToString() => $"PkceChallenge {{ Method = {Method}, Challenge = {Challenge} }}";
}
