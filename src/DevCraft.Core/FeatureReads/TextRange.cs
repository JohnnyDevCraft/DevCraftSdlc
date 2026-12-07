namespace DevCraft.Core.FeatureReads;

/// <summary>The optional <c>offset</c> and <c>length</c> of a chunked read, in UTF-16 code units.</summary>
public static class TextRange
{
    /// <summary>Parses the optional <c>offset</c> and <c>length</c> query values.</summary>
    public static bool TryParse(string? offsetText, string? lengthText, out int offset, out int? length, out string error)
    {
        offset = 0;
        length = null;
        error = "";
        if (!string.IsNullOrEmpty(offsetText) && !int.TryParse(offsetText, System.Globalization.NumberStyles.AllowLeadingSign, System.Globalization.CultureInfo.InvariantCulture, out offset))
        {
            error = "offset must be a whole number of UTF-16 code units.";
            return false;
        }

        if (!string.IsNullOrEmpty(lengthText))
        {
            if (!int.TryParse(lengthText, System.Globalization.NumberStyles.AllowLeadingSign, System.Globalization.CultureInfo.InvariantCulture, out var parsed))
            {
                error = "length must be a whole number of UTF-16 code units.";
                return false;
            }

            length = parsed;
        }

        return true;
    }
}
