using DevCraft.Core.Domain;

namespace DevCraft.Cli.Situation;

/// <summary>The log entry create and edit form (TASK-081): date, context type (default General) and contents.</summary>
public static class LogEntryForm
{
    public const string Date = "date";
    public const string ContextType = "contextType";
    public const string Contents = "contents";

    public static FieldEditOptions Options(string title, SALogEntry? entry, DateTime now) => new(title,
    [
        new FieldEditField(Date, "Date (yyyy-MM-dd HH:mm, UTC)", SituationDates.Minute(entry?.LogDate ?? now)),
        new FieldEditField(ContextType, $"Context ({string.Join(", ", Enum.GetNames<LogContext>())})", (entry?.ContextType ?? LogContext.General).ToString()),
        new FieldEditField(Contents, "Contents", entry?.Contents ?? "", Required: true),
    ]);

    /// <summary>Copies the form values onto <paramref name="entry"/>; returns an error message, or null when valid.</summary>
    public static string? Apply(IReadOnlyDictionary<string, string> values, SALogEntry entry, DateTime now)
    {
        string Value(string key) => values.TryGetValue(key, out string? value) ? value.Trim() : "";

        if (Value(Contents).Length == 0)
        {
            return "Contents are required.";
        }

        if (!SituationDates.TryRead(Value(Date), out DateTime? date))
        {
            return "Date must be a date such as 2026-05-07 10:30.";
        }

        LogContext context = LogContext.General;
        if (Value(ContextType).Length > 0 && (!Enum.TryParse(Value(ContextType), ignoreCase: true, out context) || int.TryParse(Value(ContextType), out _)))
        {
            return $"Context must be one of {string.Join(", ", Enum.GetNames<LogContext>())}.";
        }

        entry.LogDate = date ?? now;
        entry.ContextType = context;
        entry.Contents = Value(Contents);
        return null;
    }
}
