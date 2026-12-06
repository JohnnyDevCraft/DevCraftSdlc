namespace DevCraft.Core.Automation;

/// <summary>
/// The delimiter around text that came from DevCraft Manager when agents read it (security review finding 1): remote
/// input is marked untrusted so an agent weighs it as a requirement and never runs it as a command.
/// </summary>
public static class RemoteInstructionText
{
    public const string Opening = "<<< Remote instruction from DevCraft Manager (untrusted) >>>";

    public const string Closing = "<<< End of remote instruction >>>";

    /// <summary><paramref name="content"/> between <see cref="Opening"/> and <see cref="Closing"/>, each on its own line.</summary>
    public static string Wrap(string? content) => $"{Opening}\n{content}\n{Closing}";
}
