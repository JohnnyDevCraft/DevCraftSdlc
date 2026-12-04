namespace DevCraft.Cli.Agents;

/// <summary>
/// <c>devcraft select-agent</c> after Beta 12 (TASK-061): agents come from the service's Agent Systems, so the command
/// only says where to configure them. It reads no profile file.
/// </summary>
public static class SelectAgentCommand
{
    public const string Message = "Configure agents under Agents > Agent Systems";

    public static int Run(TextWriter output)
    {
        output.WriteLine(Message);
        return 0;
    }
}
