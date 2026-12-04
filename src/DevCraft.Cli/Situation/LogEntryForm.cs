using DevCraft.Core.Domain;

namespace DevCraft.Cli.Situation;

/// <summary>
/// The log entry create and edit form (TASK-081): date, context type (default General) and, for a new entry, contents.
/// Editing an existing entry leaves contents out of the one-line form; the screen edits them with the multi-line editor
/// so line breaks survive.
/// </summary>
public static class LogEntryForm
{
    public const string Date = "date";
    public const string ContextType = "contextType";
    public const string Contents = "contents";

    public static FieldEditOptions Options(string title, SALogEntry? entry, DateTime now)
    {
        List<FieldEditField> fields =
        [
            new FieldEditField(Date, "Date (yyyy-MM-dd HH:mm, UTC)", SituationDates.Minute(entry?.LogDate ?? now)),
            new FieldEditField(ContextType, $"Context ({string.Join(", ", Enum.GetNames<LogContext>())})", (entry?.ContextType ?? LogContext.General).ToString()),
        ];
        if (entry is null)
        {
            fields.Add(new FieldEditField(Contents, "Contents", "", Required: true));
        }

        return new FieldEditOptions(title, fields);
    }

    /// <summary>
    /// Copies the form values onto <paramref name="entry"/>; returns an error message, or null when valid. When the form
    /// has no contents field, <paramref name="contents"/> supplies them (the multi-line editor's text).
    /// </summary>
    public static string? Apply(IReadOnlyDictionary<string, string> values, SALogEntry entry, DateTime now, string? contents = null)
    {
        string Value(string key) => values.TryGetValue(key, out string? value) ? value.Trim() : "";

        string text = (contents ?? Value(Contents)).Trim();
        if (text.Length == 0)
        {
            return "Contents are required.";
        }

        if (!SituationDates.TryRead(Value(Date), out DateTime? date))
        {
            return "Date must be a date such as 2026-05-07 10:30.";
        }

        LogContext context = LogContext.General;
        if (Value(ContextType).Length > 0
            && (!Enum.TryParse(Value(ContextType), ignoreCase: true, out context)
                || !Enum.IsDefined(context)
                || !Enum.GetNames<LogContext>().Contains(Value(ContextType), StringComparer.OrdinalIgnoreCase)))
        {
            // Only a single defined name: TryParse also accepts numbers and OR'd lists ("Task, Project" = Interaction).
            return $"Context must be one of {string.Join(", ", Enum.GetNames<LogContext>())}.";
        }

        entry.LogDate = date ?? now;
        entry.ContextType = context;
        entry.Contents = text;
        return null;
    }
}
