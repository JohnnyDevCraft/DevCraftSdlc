using System.Buffers.Text;
using System.Globalization;
using System.Text;

namespace DevCraft.Service.Operations.Retrieval;

/// <summary>
/// An opaque keyset cursor (WI-132 R2.1, R1.7): the owner it belongs to, the snapshot it fixes (the newest log sequence
/// or a manifest revision) and the position reached. Base64url, so it travels in a query string as is.
/// </summary>
public sealed record RetrievalCursor(string Owner, string Snapshot, long Position)
{
    public string Encode() =>
        Base64Url.EncodeToString(Encoding.UTF8.GetBytes($"{Owner}|{Snapshot}|{Position.ToString(CultureInfo.InvariantCulture)}"));

    /// <summary>Null when the text is not a cursor this service wrote.</summary>
    public static RetrievalCursor? Decode(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        try
        {
            var parts = Encoding.UTF8.GetString(Base64Url.DecodeFromChars(text)).Split('|');
            return parts.Length == 3 && long.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out var position)
                ? new RetrievalCursor(parts[0], parts[1], position)
                : null;
        }
        catch (FormatException)
        {
            return null;
        }
    }
}
