using System.Text;
using System.Text.RegularExpressions;

namespace DevCraft.Cli.Tests.Beta12.Release;

/// <summary>
/// Reads the endpoints the UI's <c>api.service.ts</c> calls: every <c>this.get/post/put/delete(...)</c> and
/// <c>this.request('METHOD', ...)</c> whose arguments hold an <c>/api/...</c> string or template literal.
/// </summary>
internal static partial class UiApiCallParser
{
    public static IReadOnlyList<ApiEndpoint> Parse(string source)
    {
        List<ApiEndpoint> endpoints = [];
        foreach (Match call in CallStart().Matches(source))
        {
            string arguments = ReadArguments(source, call.Index + call.Length);
            string method = call.Groups["verb"].Success
                ? call.Groups["verb"].Value.ToUpperInvariant()
                : call.Groups["method"].Value;

            foreach (string literal in Literals(arguments).Where(l => l.StartsWith("/api/", StringComparison.Ordinal)))
            {
                ApiEndpoint endpoint = new(method, Normalize(literal));
                if (!endpoints.Contains(endpoint))
                {
                    endpoints.Add(endpoint);
                }
            }
        }

        return endpoints;
    }

    /// <summary>
    /// <c>${...}</c> becomes <c>{}</c>; a placeholder glued to the end of a segment (a query suffix such as
    /// <c>${qs ? ... : ''}</c>) and any <c>?query</c> are dropped.
    /// </summary>
    private static string Normalize(string literal)
    {
        StringBuilder path = new();
        for (int i = 0; i < literal.Length; i++)
        {
            if (literal[i] == '$' && i + 1 < literal.Length && literal[i + 1] == '{')
            {
                i = SkipBraces(literal, i + 1);
                path.Append("{}");
                continue;
            }

            path.Append(literal[i]);
        }

        string text = path.ToString();
        int query = text.IndexOf('?', StringComparison.Ordinal);
        if (query >= 0)
        {
            text = text[..query];
        }

        string[] segments = text.Split('/');
        for (int s = 0; s < segments.Length; s++)
        {
            if (segments[s].StartsWith("{}", StringComparison.Ordinal))
            {
                segments[s] = "{}";
            }
            else if (segments[s].Contains("{}", StringComparison.Ordinal))
            {
                segments[s] = segments[s].Replace("{}", string.Empty, StringComparison.Ordinal);
            }
        }

        return string.Join('/', segments);
    }

    /// <summary>The argument text from just after the call's opening parenthesis to its matching close.</summary>
    private static string ReadArguments(string source, int start)
    {
        int depth = 1;
        int i = start;
        while (i < source.Length)
        {
            char c = source[i];
            if (c is '\'' or '"' or '`')
            {
                i = SkipLiteral(source, i) + 1;
                continue;
            }

            if (c == '(')
            {
                depth++;
            }
            else if (c == ')' && --depth == 0)
            {
                return source[start..i];
            }

            i++;
        }

        throw new FormatException($"Unbalanced call starting at offset {start}.");
    }

    /// <summary>The contents of every top-level string or template literal in the text.</summary>
    private static IEnumerable<string> Literals(string text)
    {
        int i = 0;
        while (i < text.Length)
        {
            if (text[i] is '\'' or '"' or '`')
            {
                int end = SkipLiteral(text, i);
                yield return text[(i + 1)..end];
                i = end + 1;
                continue;
            }

            i++;
        }
    }

    /// <summary>The index of the quote that closes the literal opened at <paramref name="open"/>.</summary>
    private static int SkipLiteral(string text, int open)
    {
        char quote = text[open];
        for (int i = open + 1; i < text.Length; i++)
        {
            if (text[i] == '\\')
            {
                i++;
            }
            else if (quote == '`' && text[i] == '$' && i + 1 < text.Length && text[i + 1] == '{')
            {
                i = SkipBraces(text, i + 1);
            }
            else if (text[i] == quote)
            {
                return i;
            }
        }

        throw new FormatException($"Unterminated literal at offset {open}.");
    }

    /// <summary>The index of the brace that closes the one at <paramref name="open"/>, stepping over nested literals.</summary>
    private static int SkipBraces(string text, int open)
    {
        int depth = 0;
        for (int i = open; i < text.Length; i++)
        {
            if (text[i] is '\'' or '"' or '`')
            {
                i = SkipLiteral(text, i);
            }
            else if (text[i] == '{')
            {
                depth++;
            }
            else if (text[i] == '}' && --depth == 0)
            {
                return i;
            }
        }

        throw new FormatException($"Unbalanced placeholder at offset {open}.");
    }

    [GeneratedRegex(@"this\.(?:(?<verb>get|post|put|delete)|request(?:<[^>(]*>)?\(\s*'(?<method>GET|POST|PUT|DELETE)'\s*,)(?(verb)(?:<[^>(]*>)?\()")]
    private static partial Regex CallStart();
}
