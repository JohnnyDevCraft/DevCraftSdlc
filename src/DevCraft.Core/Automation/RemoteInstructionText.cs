using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace DevCraft.Core.Automation;

/// <summary>
/// The delimiter around text that came from DevCraft Manager when agents read it (security review finding 1): remote
/// input is marked untrusted so an agent weighs it as a requirement and never runs it as a command.
/// </summary>
public static partial class RemoteInstructionText
{
    public const string Opening = "<<< Remote instruction from DevCraft Manager (untrusted) >>>";

    public const string Closing = "<<< End of remote instruction >>>";

    /// <summary>
    /// <paramref name="content"/> between <see cref="Opening"/> and <see cref="Closing"/>, each on its own line. Every
    /// <c>&lt;&lt;&lt;</c> and <c>&gt;&gt;&gt;</c> in the content is replaced with a look-alike first, so remote text can
    /// neither close the block early nor open a second one (PR #8 review 2, security finding 2). Invisible format characters
    /// (Unicode category Cf, such as zero-width spaces) are removed before that, so they cannot hide a marker from it (PR #8
    /// review 3, security finding 1).
    /// </summary>
    public static string Wrap(string? content) => $"{Opening}\n{Neutralize(content)}\n{Closing}";

    /// <summary>The content of a wrapped text, for people to read (UI and CLI); text that is not wrapped is returned as is.</summary>
    public static string? Unwrap(string? text) =>
        text is not null
        && text.Length >= Opening.Length + Closing.Length + 2
        && text.StartsWith(Opening + "\n", StringComparison.Ordinal)
        && text.EndsWith("\n" + Closing, StringComparison.Ordinal)
            ? text[(Opening.Length + 1)..^(Closing.Length + 1)]
            : text;

    /// <summary>
    /// True when <paramref name="content"/> reads like either marker once look-alike characters are folded (NFKC) and
    /// invisible ones removed, whatever brackets surround it: a model reading the text could take it for the end of the
    /// untrusted block (PR #8 review 3, security finding 1).
    /// </summary>
    public static bool ImitatesMarkers(string? content) =>
        content is not null && MarkerPhrase().IsMatch(WithoutFormatCharacters(content.Normalize(NormalizationForm.FormKC)));

    /// <summary>The content with format characters removed and markers replaced, as it appears inside <see cref="Wrap"/>.</summary>
    public static string? Neutralize(string? content) =>
        content is null
            ? null
            : WithoutFormatCharacters(content)
                .Replace("<<<", "\u2039\u2039\u2039", StringComparison.Ordinal)
                .Replace(">>>", "\u203A\u203A\u203A", StringComparison.Ordinal);

    private static string WithoutFormatCharacters(string text)
    {
        if (!text.Any(c => char.GetUnicodeCategory(c) == UnicodeCategory.Format))
        {
            return text;
        }

        var builder = new StringBuilder(text.Length);
        foreach (var c in text)
        {
            if (char.GetUnicodeCategory(c) != UnicodeCategory.Format)
            {
                builder.Append(c);
            }
        }

        return builder.ToString();
    }

    [GeneratedRegex(@"end[\W_]+of[\W_]+remote[\W_]+instruction|remote[\W_]+instruction[\W_]+from", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex MarkerPhrase();
}
