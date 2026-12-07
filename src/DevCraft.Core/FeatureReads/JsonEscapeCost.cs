using System.Text;
using System.Text.Encodings.Web;

namespace DevCraft.Core.FeatureReads;

/// <summary>
/// UTF-8 bytes one UTF-16 unit takes inside a JSON string written by the service (WI-8 D2). The service uses the
/// default encoder, which escapes every non-ASCII character and HTML-sensitive ones as <c>\uXXXX</c>; each surrogate
/// half is one such escape. Costs come from the real encoder and are cached per unit.
/// </summary>
internal static class JsonEscapeCost
{
    private static readonly byte[] Cache = new byte[char.MaxValue + 1];

    public static int Of(char c)
    {
        if (char.IsSurrogate(c))
        {
            return 6;
        }

        var cost = Cache[c];
        if (cost == 0)
        {
            var encoder = ServiceJson.Options.Encoder ?? JavaScriptEncoder.Default;
            cost = (byte)Encoding.UTF8.GetByteCount(encoder.Encode(c.ToString()));
            Cache[c] = cost;
        }

        return cost;
    }
}
