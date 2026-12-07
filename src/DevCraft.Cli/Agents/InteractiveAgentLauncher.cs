using System.ComponentModel;
using DevCraft.Core.Automation;

namespace DevCraft.Cli.Agents;

/// <summary>
/// Runs an agent conversation in the current terminal (Beta 12 TASK-016): the prompt goes to a file in a private
/// per-run temp folder (mode 0700 on Unix), the command comes from the Agent System's configured interactive arguments
/// unchanged, and the command line is shown before the launch. The runner waits for the agent to exit, so the folder
/// is deleted afterwards. A command that can't be built or started is reported, not thrown.
/// </summary>
public sealed class InteractiveAgentLauncher(IInteractiveProcessRunner runner, IShellRunner shell, IConsoleInteraction console)
{
    /// <summary>Returned when nothing was launched; the reason has already been reported.</summary>
    public const int NotStarted = -1;

    public int Launch(AgentChoice choice, string prompt, string workingDirectory)
    {
        DirectoryInfo folder = Directory.CreateTempSubdirectory("devcraft-");
        try
        {
            string promptFile = Path.Combine(folder.FullName, "prompt.md");
            File.WriteAllText(promptFile, prompt);
            string command;
            try
            {
                command = AgentCommandBuilder.BuildInteractive(choice.System, choice.Model, choice.ThinkingLevel, promptFile, shell, operatorPresent: true);
            }
            catch (InvalidOperationException exception)
            {
                console.WriteStatus(exception.Message);
                return NotStarted;
            }

            console.WriteStatus($"Running: {command}");
            try
            {
                return runner.Run(command, workingDirectory);
            }
            catch (Exception exception) when (exception is Win32Exception or InvalidOperationException)
            {
                console.WriteStatus($"Could not start {choice.System.Name}: {exception.Message}");
                return NotStarted;
            }
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }
}
