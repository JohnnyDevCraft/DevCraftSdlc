using System.Globalization;

namespace DevCraft.Cli.Situation;

/// <summary>How the situational screens show and read dates: <c>yyyy-MM-dd</c> or <c>yyyy-MM-dd HH:mm</c>, in UTC.</summary>
public static class SituationDates
{
    public static string Day(DateTime? value) => value?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "";

    public static string Minute(DateTime value) => value.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);

    /// <summary>Reads a date or date and time; blank gives null. Returns false when the text is not a date.</summary>
    public static bool TryRead(string? text, out DateTime? value)
    {
        value = null;
        if (string.IsNullOrWhiteSpace(text))
        {
            return true;
        }

        if (!DateTime.TryParse(text.Trim(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out DateTime parsed))
        {
            return false;
        }

        value = parsed;
        return true;
    }

    /// <summary>One line of contents for a list row.</summary>
    public static string Preview(string? text, int width = 70)
    {
        string line = (text ?? "").ReplaceLineEndings(" ").Trim();
        return line.Length > width ? line[..(width - 1)] + "…" : line;
    }
}
