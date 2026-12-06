using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace DevCraft.Core.ManagerSync;

/// <summary>
/// The one JSON form of a Manager DTO, used both for the wire and for change detection: properties in declaration order,
/// nulls written, no indentation. Serializing the same DTO always gives the same bytes, so its hash is canonical (D5).
/// </summary>
public static class ManagerSyncCanonicalJson
{
    public static readonly JsonSerializerOptions Options = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        WriteIndented = false,
    };

    public static byte[] SerializeToUtf8Bytes(object dto) => JsonSerializer.SerializeToUtf8Bytes(dto, dto.GetType(), Options);

    public static string Serialize(object dto) => JsonSerializer.Serialize(dto, dto.GetType(), Options);

    /// <summary>Lowercase hex SHA-256 of the DTO's canonical JSON.</summary>
    public static string Hash(object dto) => Sha256(SerializeToUtf8Bytes(dto));

    /// <summary>Lowercase hex SHA-256 of a document's UTF-8 bytes, as Manager computes <c>content_hash</c>.</summary>
    public static string ContentHash(string contents) => Sha256(Encoding.UTF8.GetBytes(contents));

    private static string Sha256(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
}
