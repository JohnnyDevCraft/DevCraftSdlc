namespace DevCraft.Core.Automation;

/// <summary>
/// The delimiter around text that came from DevCraft Manager when agents read it (security review finding 1): remote
/// input is marked untrusted so an agent weighs it as a requirement and never runs it as a command.
/// </summary>
public static class RemoteInstructionText
{
    public const string Opening = "<<< Remote instruction from DevCraft Manager (untrusted) >>>";

    public const string Closing = "<<< End of remote instruction >>>";

    /// <summary>
    /// <paramref name="content"/> between <see cref="Opening"/> and <see cref="Closing"/>, each on its own line. Every
    /// <c>&lt;&lt;&lt;</c> and <c>&gt;&gt;&gt;</c> in the content is replaced with a look-alike first, so remote text can
    /// neither close the block early nor open a second one (PR #8 review 2, security finding 2).
    /// </summary>
    public static string Wrap(string? content) => $"{Opening}\n{Neutralize(content)}\n{Closing}";

    /// <summary>The content of a wrapped text, for people to read (UI and CLI); text that is not wrapped is returned as is.</summary>
    public static string? Unwrap(string? text) =>
        text is not null && text.StartsWith(Opening + "\n", StringComparison.Ordinal) && text.EndsWith("\n" + Closing, StringComparison.Ordinal)
            ? text[(Opening.Length + 1)..^(Closing.Length + 1)]
            : text;

    private static string? Neutralize(string? content) =>
        content?.Replace("<<<", "\u2039\u2039\u2039", StringComparison.Ordinal).Replace(">>>", "\u203A\u203A\u203A", StringComparison.Ordinal);
}
