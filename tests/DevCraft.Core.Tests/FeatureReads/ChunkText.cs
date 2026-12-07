namespace DevCraft.Core.Tests.FeatureReads;

/// <summary>Test texts that stress JSON escaping and UTF-16 boundaries.</summary>
public static class ChunkText
{
    /// <summary>Surrogate pairs, line endings, quotes, backslashes, a control character and HTML-sensitive characters.</summary>
    public static string Mixed(int approximateLength)
    {
        const string unit = "Line 😀 one\r\n\"quoted\" \\path\\ \u0001 <tag> & é\n🚀x";
        var builder = new System.Text.StringBuilder(approximateLength + unit.Length);
        while (builder.Length < approximateLength)
        {
            builder.Append(unit);
        }

        return builder.ToString();
    }
}
