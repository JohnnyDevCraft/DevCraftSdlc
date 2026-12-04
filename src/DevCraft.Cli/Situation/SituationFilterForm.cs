using DevCraft.Core.Api.Contracts;

namespace DevCraft.Cli.Situation;

/// <summary>Search text and date range for the log entry and summary lists (TASK-081, TASK-082).</summary>
public static class SituationFilterForm
{
    public const string Contains = "contains";
    public const string From = "from";
    public const string To = "to";

    public static FieldEditOptions Options(string title, SituationQuery current) => new(title,
    [
        new FieldEditField(Contains, "Contains", current.Contains ?? ""),
        new FieldEditField(From, "From (yyyy-MM-dd, UTC)", SituationDates.Day(current.From)),
        new FieldEditField(To, "To (yyyy-MM-dd, UTC)", SituationDates.Day(current.To)),
    ]);

    /// <summary>The filter the form describes, or an error message.</summary>
    public static (SituationQuery? Query, string? Error) Read(IReadOnlyDictionary<string, string> values)
    {
        string Value(string key) => values.TryGetValue(key, out string? value) ? value.Trim() : "";

        if (!SituationDates.TryRead(Value(From), out DateTime? from) || !SituationDates.TryRead(Value(To), out DateTime? to))
        {
            return (null, "From and To must be dates such as 2026-05-01.");
        }

        if (from > to)
        {
            return (null, "From must not be later than To.");
        }

        return (new SituationQuery(Value(Contains).Length == 0 ? null : Value(Contains), from, to), null);
    }

    /// <summary>A note above the list describing the active filter, or null when none is set.</summary>
    public static string? Note(SituationQuery query)
    {
        List<string> parts = [];
        if (!string.IsNullOrWhiteSpace(query.Contains))
        {
            parts.Add($"contains \"{query.Contains}\"");
        }

        if (query.From is not null)
        {
            parts.Add($"from {SituationDates.Day(query.From)}");
        }

        if (query.To is not null)
        {
            parts.Add($"to {SituationDates.Day(query.To)}");
        }

        return parts.Count == 0 ? null : "Filter: " + string.Join(", ", parts) + " (/ to change)";
    }
}
