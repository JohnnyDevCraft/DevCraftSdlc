using System.Security.Cryptography;
using System.Text;

namespace DevCraft.Core.Retrieval;

/// <summary>A short content hash used as the revision of a resource that has no version column.</summary>
public static class ContentRevision
{
    /// <summary>The first 16 hex characters of the SHA-256 of the UTF-8 text.</summary>
    public static string Of(string text) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..16];
}
