namespace DevCraft.Core.FeatureReads;

/// <summary>An <c>after</c> or <c>before</c> bound of the log index: a log ID of the Feature, or a date.</summary>
public sealed record LogBound(Guid? LogId, DateTime? Date)
{
    public static bool TryParse(string? text, out LogBound? bound)
    {
        bound = null;
        if (string.IsNullOrWhiteSpace(text))
        {
            return true;
        }

        if (Guid.TryParse(text, out var id))
        {
            bound = new LogBound(id, null);
            return true;
        }

        if (DateTime.TryParse(text, System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out var date))
        {
            bound = new LogBound(null, DateTime.SpecifyKind(date, DateTimeKind.Unspecified));
            return true;
        }

        return false;
    }

    public override string ToString() => LogId?.ToString() ?? Date?.Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "";
}
