namespace DevCraft.Cli;

public sealed class TerminalRepositoryDocumentAgent : IRepositoryDocumentAgent
{
    private readonly string operation;

    public TerminalRepositoryDocumentAgent(string operation = "document update")
    {
        this.operation = operation;
    }

    public string Run(StartupContext context, SupportedTerminalClient client, string prompt)
    {
        return TerminalScanRunner.Run(context, client, prompt, operation);
    }
}
