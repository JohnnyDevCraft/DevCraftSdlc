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
        var systems = session.Call(ct => session.Client.GetAgentSystemsAsync(ct));
        var settings = session.Call(ct => session.Client.GetSettingsAsync(ct));
        if (!systems.IsSuccess || !settings.IsSuccess)
        {
            session.Report(systems.IsSuccess ? settings : systems);
            return false;
        }

        AgentChoice? choice = new AgentSelectionPrompt(session.Console).Choose(systems.Value ?? [], settings.Value!, title);
        if (choice is null)
        {
            return false;
        }

        OperatorShell operatorShell = new(settings.Value!.Shell.Executable);
        new InteractiveAgentLauncher(runner ?? new ShellInteractiveProcessRunner(operatorShell), shell ?? operatorShell, session.Console)
            .Launch(choice, prompt, workingDirectory);
        return true;
    }
}
