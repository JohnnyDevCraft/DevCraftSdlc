using System.Text;
using System.Text.RegularExpressions;

namespace DevCraft.Core.Announce;

/// <summary>
/// Makes text safe and short enough to speak (WI-140 R1.2, R1.3, R6.1): agent text loses Markdown, code, URLs and control
/// characters and is capped at a sentence end; Work Item names lose their type prefix and are cut to a few words. The
/// cleaned text travels with the announcement only; comments and documents are never changed.
/// </summary>
public static partial class AnnounceText
{
    public const int MaxAgentTextLength = 300;

    private const int ShortNameWords = 6;

    /// <summary>Trimmed text, or null when it is missing, empty or whitespace (R1.2).</summary>
    public static string? Normalize(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    /// <summary>Plain speakable text capped at <see cref="MaxAgentTextLength"/>, or null when nothing is left.</summary>
    public static string? Clean(string? text)
    {
        if (Normalize(text) is not { } value)
        {
            return null;
        }

        value = CodeFence().Replace(value, " ");
        value = MarkdownLink().Replace(value, "$1");
        value = BareUrl().Replace(value, " ");
        value = HeadingMark().Replace(value, "");
        value = ListMark().Replace(value, "");
        value = value.Replace("`", "", StringComparison.Ordinal);
        value = Emphasis().Replace(value, "");
        var plain = new StringBuilder(value.Length);
        foreach (var c in value)
        {
            plain.Append(char.IsControl(c) ? ' ' : c);
        }

        value = Whitespace().Replace(plain.ToString(), " ").Trim();
        return value.Length == 0 ? null : Cap(value, MaxAgentTextLength);
    }

    /// <summary>
    /// The Work Item name to speak (R6.1): without a leading type prefix such as "Feature –", cut at the first colon or
    /// spaced dash that leaves at least two words, otherwise the first six words.
    /// </summary>
    public static string ShortName(string? name)
    {
        var value = Whitespace().Replace(Normalize(name) ?? "", " ");
        value = TypePrefix().Replace(value, "").Trim();
        var cut = Separator().Match(value);
        if (cut.Success && cut.Index > 0 && WordCount(value[..cut.Index]) >= 2)
        {
            value = value[..cut.Index].Trim();
        }

        var words = value.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return string.Join(' ', words.Take(ShortNameWords));
    }

    /// <summary>Text cut to at most <paramref name="max"/> characters, at the last sentence end, else the last word boundary.</summary>
    public static string Cap(string text, int max)
    {
        if (text.Length <= max)
        {
            return text;
        }

        var head = text[..max];
        var sentence = head.LastIndexOfAny(['.', '!', '?']);
        if (sentence > 0)
        {
            return head[..(sentence + 1)].Trim();
        }

        var space = head.LastIndexOf(' ');
        return (space > 0 ? head[..space] : head).Trim();
    }

    private static int WordCount(string text) => text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;

    [GeneratedRegex("```.*?(```|$)", RegexOptions.Singleline)]
    private static partial Regex CodeFence();

    [GeneratedRegex(@"!?\[([^\]]*)\]\([^)]*\)")]
    private static partial Regex MarkdownLink();

    [GeneratedRegex(@"\b(?:https?|ftp|file)://\S+|\bwww\.\S+", RegexOptions.IgnoreCase)]
    private static partial Regex BareUrl();

    [GeneratedRegex(@"(?m)^\s{0,3}#{1,6}\s*")]
    private static partial Regex HeadingMark();

    [GeneratedRegex(@"(?m)^\s*(?:[-*+]|\d+[.)])\s+")]
    private static partial Regex ListMark();

    [GeneratedRegex(@"(\*\*|__|\*|~~)")]
    private static partial Regex Emphasis();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();

    [GeneratedRegex(@"^(?:Feature|Bug|Enabler|Task|Story|Epic)\s*[-–—:]\s*", RegexOptions.IgnoreCase)]
    private static partial Regex TypePrefix();

    [GeneratedRegex(@":|\s[-–—]\s")]
    private static partial Regex Separator();
}
