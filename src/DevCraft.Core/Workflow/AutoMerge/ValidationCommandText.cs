namespace DevCraft.Core.Workflow.AutoMerge;

/// <summary>
/// Refuses a submitted build or test command that could hide its own exit code (WI-145 R34; Code Review finding 1, Security
/// Review finding 2). The exit code of a pipe is that of its last command, a list ends with its last command, <c>||</c>
/// turns a failure into a success and a background job is not waited for. DevCraft keeps the whole log itself, so none of
/// them is needed. This is one of three guards: the prompt asks for bare commands and a reported test failure always fails.
/// A script the command starts can still do anything; the text check cannot see into it.
/// </summary>
public static class ValidationCommandText
{
    /// <summary>Null when the command may run, else why it may not.</summary>
    public static string? Refusal(string command)
    {
        var text = command.Trim();
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            var what = c switch
            {
                '|' => "a pipe or `||`",
                ';' => "a `;`",
                '\n' or '\r' => "more than one line",
                '`' => "a backtick",
                // At the very start it is PowerShell's call operator (`& 'C:\path with spaces\tool.exe'`), not a background job.
                '&' when i > 0 && IsLoneAmpersand(text, i) => "a background `&`",
                _ => null,
            };
            if (what is not null)
            {
                return $"The command contains {what}, which can hide its exit code. Submit the build or test command bare, or join "
                       + "steps with `&&`: DevCraft keeps the whole log, so there is no need to filter or trim the output.";
            }
        }

        return null;
    }

    /// <summary>True for an <c>&amp;</c> that is not part of <c>&amp;&amp;</c> or a redirection such as <c>2&gt;&amp;1</c> or <c>&amp;&gt;</c>.</summary>
    private static bool IsLoneAmpersand(string text, int i)
    {
        var before = i > 0 ? text[i - 1] : ' ';
        var after = i + 1 < text.Length ? text[i + 1] : ' ';
        return before is not ('&' or '>' or '<') && after is not ('&' or '>');
    }
}
