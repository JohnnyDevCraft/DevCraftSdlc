namespace DevCraft.Cli.Library;

/// <summary><c>devcraft merge</c> after Beta 12 (TASK-069): library content is imported through the service.</summary>
public static class MergeCommand
{
    public const string Message = "Import library content under Library > Import Existing Library";

    public static int Run(TextWriter output)
    {
        output.WriteLine(Message);
        return 0;
    }
}
