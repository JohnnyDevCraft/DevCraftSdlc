using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace DevCraft.Core.FeatureReads;

/// <summary>
/// Opaque continuation tokens for keyset pages (WI-8 D6): a base64url payload and a 16-byte HMAC-SHA256. The key and its
/// 8-byte ID are random for each service process and never derived from the API token, so a cursor issued before a
/// restart reads as <see cref="CursorCheck.Expired"/>.
/// </summary>
public sealed class LogCursor
{
    private const int Version = 1;
    private const int MacBytes = 16;

    private readonly byte[] _key;
    private readonly string _keyId;

    public LogCursor(byte[] key, byte[] keyId)
    {
        _key = key.ToArray();
        _keyId = Base64Url(keyId);
    }

    public static LogCursor CreateRandom() => new(RandomNumberGenerator.GetBytes(32), RandomNumberGenerator.GetBytes(8));

    public string Issue(Guid featureId, string filterHash, DateTime? date, Guid logId)
    {
        var payload = JsonSerializer.SerializeToUtf8Bytes(new CursorPayload(Version, _keyId, featureId, filterHash, date?.Ticks, logId));
        return $"{Base64Url(payload)}.{Base64Url(Mac(payload))}";
    }

    public CursorCheck Read(string token, Guid featureId, string filterHash, out CursorPosition position)
    {
        position = null!;
        var dot = token.IndexOf('.');
        if (dot <= 0 || !TryBase64Url(token[..dot], out var payload) || !TryBase64Url(token[(dot + 1)..], out var mac))
        {
            return CursorCheck.Invalid;
        }

        CursorPayload? parsed;
        try
        {
            parsed = JsonSerializer.Deserialize<CursorPayload>(payload);
        }
        catch (JsonException)
        {
            return CursorCheck.Invalid;
        }

        if (parsed is null || parsed.V != Version || string.IsNullOrEmpty(parsed.K))
        {
            return CursorCheck.Invalid;
        }

        if (parsed.K != _keyId)
        {
            return CursorCheck.Expired;
        }

        if (mac.Length != MacBytes || !CryptographicOperations.FixedTimeEquals(mac, Mac(payload))
            || parsed.F != featureId || parsed.H != filterHash)
        {
            return CursorCheck.Invalid;
        }

        position = new CursorPosition(parsed.D is { } ticks ? new DateTime(ticks, DateTimeKind.Unspecified) : null, parsed.I);
        return CursorCheck.Valid;
    }

    private byte[] Mac(byte[] payload) => HMACSHA256.HashData(_key, payload)[..MacBytes];

    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static bool TryBase64Url(string text, out byte[] bytes)
    {
        bytes = [];
        var normalized = text.Replace('-', '+').Replace('_', '/');
        normalized += (normalized.Length % 4) switch { 2 => "==", 3 => "=", _ => "" };
        try
        {
            bytes = Convert.FromBase64String(normalized);
            return bytes.Length > 0;
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
