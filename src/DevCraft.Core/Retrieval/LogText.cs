using DevCraft.Core.Automation;
using DevCraft.Core.Domain;
using DevCraft.Core.Workflow;

namespace DevCraft.Core.Retrieval;

/// <summary>
/// The text of a log entry as agents are served it (WI-132 R2.11): Manager input is neutralized in full before anything
/// measures, previews or splits it; local text is served as stored.
/// </summary>
public static class LogText
{
    public static bool IsRemote(string? origin) => origin == LogAuthor.ManagerOrigin;

    /// <summary>The served text, unwrapped: chunks and lengths count this text.</summary>
    public static string Served(string? content, string? origin) =>
        (IsRemote(origin) ? RemoteInstructionText.Neutralize(content) : content) ?? "";

    public static string Served(FeatureLog log) => Served(log.Content, log.Origin);

    /// <summary>A served slice or preview wrapped in its own untrusted markers when the entry came from Manager.</summary>
    public static string Wrap(string servedSlice, string? origin) =>
        IsRemote(origin) ? $"{RemoteInstructionText.Opening}\n{servedSlice}\n{RemoteInstructionText.Closing}" : servedSlice;

    /// <summary>
    /// At most <paramref name="maxChars"/> (default <see cref="ResponseBudget.PreviewChars"/>) characters of served text,
    /// never ending on a lone surrogate, and wrapped when remote (WI-132 A13). The served text is cut before it is wrapped,
    /// so a shorter preview keeps both markers.
    /// </summary>
    public static string Preview(string? content, string? origin, int maxChars = ResponseBudget.PreviewChars)
    {
        var served = Served(content, origin);
        var preview = served.Length <= maxChars ? served : served[..maxChars];
        if (preview.Length > 0 && char.IsHighSurrogate(preview[^1]))
        {
            preview = preview[..^1];
        }

        return Wrap(preview, origin);
    }
}
