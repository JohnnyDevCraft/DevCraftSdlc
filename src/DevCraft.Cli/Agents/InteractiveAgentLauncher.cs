using DevCraft.Core.Automation;

namespace DevCraft.Cli.Agents;

/// <summary>
/// Runs an agent conversation in the current terminal (Beta 12 TASK-016): the prompt goes to a temp file, the command
/// comes from the Agent System's configured interactive arguments unchanged, and the command line is shown before the
/// launch. The prompt file is deleted afterwards.
/// </summary>
public sealed class InteractiveAgentLauncher(IInteractiveProcessRunner runner, IShellRunner shell, IConsoleInteraction console)
{
    public static string PromptFolder => Path.Combine(Path.GetTempPath(), "devcraft-cli-prompts");

    public int Launch(AgentChoice choice, string prompt, string workingDirectory)
    {
        Directory.CreateDirectory(PromptFolder);
        string promptFile = Path.Combine(PromptFolder, $"prompt-{Guid.NewGuid():N}.md");
        File.WriteAllText(promptFile, prompt);
        try
        {
            string command = AgentCommandBuilder.BuildInteractive(choice.System, choice.Model, choice.ThinkingLevel, promptFile, shell);
            console.WriteStatus($"Running: {command}");
            return runner.Run(command, workingDirectory);
        }
        finally
        {
            File.Delete(promptFile);
        }
    }
}
