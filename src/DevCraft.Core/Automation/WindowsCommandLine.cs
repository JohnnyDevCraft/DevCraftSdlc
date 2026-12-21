using System.Text;

namespace DevCraft.Core.Automation;

/// <summary>Splits a Windows command line the way the C runtime does.</summary>
public static class WindowsCommandLine
{
    /// <summary>The arguments without the program path, or null when there is no command line.</summary>
    public static IReadOnlyList<string>? Arguments(string? commandLine)
    {
        var text = commandLine?.Trim(' ', '\t');
        if (string.IsNullOrEmpty(text))
        {
            return null;
        }

        var arguments = new List<string>();
        var position = EndOfProgram(text);
        while (true)
        {
            while (position < text.Length && IsSpace(text[position]))
            {
                position++;
            }

            if (position >= text.Length)
            {
                return arguments;
            }

            arguments.Add(ReadArgument(text, ref position));
        }
    }

    private static bool IsSpace(char character) => character is ' ' or '\t';

    /// <summary>The program path has its own rule: quotes only group, and a backslash is always a backslash.</summary>
    private static int EndOfProgram(string text)
    {
        var quoted = false;
        for (var position = 0; position < text.Length; position++)
        {
            if (text[position] == '"')
            {
                quoted = !quoted;
            }
            else if (!quoted && IsSpace(text[position]))
            {
                return position;
            }
        }

        return text.Length;
    }

    /// <summary>
    /// Backslashes are literal unless a quote follows: then each pair is one backslash, and an odd one escapes the quote. Two
    /// quotes inside a quoted part are one quote.
    /// </summary>
    private static string ReadArgument(string text, ref int position)
    {
        var argument = new StringBuilder();
        var quoted = false;
        while (position < text.Length && (quoted || !IsSpace(text[position])))
        {
            var slashes = 0;
            while (position < text.Length && text[position] == '\\')
            {
                slashes++;
                position++;
            }

            if (position >= text.Length || text[position] != '"')
            {
                argument.Append('\\', slashes);
                if (slashes == 0)
                {
                    argument.Append(text[position++]);
                }

                continue;
            }

            argument.Append('\\', slashes / 2);
            position++;
            if (slashes % 2 == 1)
            {
                argument.Append('"');
            }
            else if (quoted && position < text.Length && text[position] == '"')
            {
                argument.Append('"');
                position++;
            }
            else
            {
                quoted = !quoted;
            }
        }

        return argument.ToString();
    }
}
