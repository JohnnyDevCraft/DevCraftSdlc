using DevCraft.Cli.Agents;
using DevCraft.Core.Automation;

namespace DevCraft.Cli.Projects;

/// <summary>
/// Builds the agent runners for the project flows from the session's console. Production runs agents through the
/// operator's shell; tests pass fakes; <see cref="None"/> has no runners and the flows say so.
/// </summary>
public sealed class ProjectFlowsFactory(Func<IConsoleInteraction, ProjectAgentTools?> create)
{
    public static readonly ProjectFlowsFactory None = new(_ => null);

    public static ProjectFlowsFactory Production { get; } = new(console =>
    {
        OperatorShell shell = new();
        return new ProjectAgentTools(
            new InteractiveAgentLauncher(new ShellInteractiveProcessRunner(shell), shell, console),
            new HeadlessAgentRunner(shell, new ProcessGitRunner()));
    });

    public ProjectAgentTools? Create(IConsoleInteraction console) => create(console);
}
