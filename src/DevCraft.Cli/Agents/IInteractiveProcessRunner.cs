namespace DevCraft.Cli.Agents;

/// <summary>Runs a command line in the operator's own terminal with inherited streams and waits for it to exit.</summary>
public interface IInteractiveProcessRunner
{
    int Run(string commandLine, string workingDirectory);
}
