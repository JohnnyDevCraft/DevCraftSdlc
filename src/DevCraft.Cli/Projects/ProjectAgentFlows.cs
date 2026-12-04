using DevCraft.Cli.Menus;
using DevCraft.Core.Domain;

namespace DevCraft.Cli.Projects;

/// <summary>The adapted project flows (Beta 12 TASK-053, TASK-054).</summary>
public sealed class ProjectAgentFlows(CliSession session, ProjectFlowsFactory flows)
{
    public static readonly IReadOnlyList<string> Actions = [];

    public void Run(string action, Project project)
    {
        _ = flows;
        session.Console.WriteStatus($"{action} for {project.Name} is not built yet.");
    }
}
