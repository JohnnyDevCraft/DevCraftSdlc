using DevCraft.Cli.Agents;
using DevCraft.Cli.Menus;
using DevCraft.Core.Automation;

namespace DevCraft.Cli.Library;

/// <summary>
/// An agent conversation started from the Library (Run Skill, Create Skill and the like): the operator picks a configured
/// Agent System, model and level, and the agent runs in this terminal (R5.4, R6.3). Tests pass their own runners;
/// otherwise the operator's shell from the service settings is used.
/// </summary>
public sealed class LibraryConversation(CliSession session, IInteractiveProcessRunner? runner = null, IShellRunner? shell = null)
{
    /// <summary>Runs <paramref name="prompt"/> in <paramref name="workingDirectory"/>; false when nothing was launched.</summary>
    public bool Run(string title, string prompt, string workingDirectory)
    {
        if (AgentLaunchSetup.Load(session) is not { } setup || setup.Choose(session.Console, title) is not { } choice)
        {
            return false;
        }

        OperatorShell operatorShell = setup.Shell;
        int exitCode = new InteractiveAgentLauncher(runner ?? new ShellInteractiveProcessRunner(operatorShell), shell ?? operatorShell, session.Console)
            .Launch(choice, prompt, workingDirectory);
        if (exitCode == InteractiveAgentLauncher.NotStarted)
        {
            return false;
        }

        if (exitCode != 0)
        {
            session.Console.WriteStatus($"{choice.System.Name} exited with code {exitCode}.");
        }

        return true;
    }
}
