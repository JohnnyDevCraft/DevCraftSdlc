using System.Diagnostics;
using DevCraft.Core.Automation;

namespace DevCraft.Cli.Agents;

/// <summary>Starts the command through the operator's shell in this terminal: no redirection, so the agent is interactive.</summary>
public sealed class ShellInteractiveProcessRunner(OperatorShell shell) : IInteractiveProcessRunner
{
    public int Run(string commandLine, string workingDirectory)
    {
        ProcessStartInfo info = new(shell.Executable)
        {
            WorkingDirectory = workingDirectory,
            UseShellExecute = false,
            RedirectStandardInput = false,
            RedirectStandardOutput = false,
            RedirectStandardError = false,
        };
        foreach (string argument in shell.Arguments(commandLine))
        {
            info.ArgumentList.Add(argument);
        }

        using Process process = Process.Start(info) ?? throw new InvalidOperationException($"Could not start {shell.Executable}.");
        process.WaitForExit();
        return process.ExitCode;
    }
}
