using DevCraft.Cli.Agents;
using DevCraft.Core.Automation;
using DevCraft.Core.Configuration;

namespace DevCraft.Cli.Projects;

/// <summary>
/// Builds the agent runners for the project flows from the session's console and the service settings. Production
/// runs agents through the shell configured in <c>settings.Shell</c>, like every other agent launch; tests pass fakes;
/// <see cref="None"/> has no runners and the flows say so.
/// </summary>
public sealed class ProjectFlowsFactory(Func<IConsoleInteraction, AppConfig, ProjectAgentTools>? create)
{
    public static readonly ProjectFlowsFactory None = new(null);

    public static ProjectFlowsFactory Production { get; } = new((console, settings) =>
    {
        OperatorShell shell = AgentLaunchSetup.ShellFor(settings);
        return new ProjectAgentTools(
            AgentLaunchSetup.LauncherFor(settings, console),
            new HeadlessAgentRunner(shell, new ProcessGitRunner()));
    });

    public bool Available => create is not null;

    public ProjectAgentTools Create(IConsoleInteraction console, AppConfig settings) =>
        (create ?? throw new InvalidOperationException("Agent flows are not available in this session."))(console, settings);
}
