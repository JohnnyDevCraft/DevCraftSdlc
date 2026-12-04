using DevCraft.Cli.Menus;

namespace DevCraft.Cli.Projects;

/// <summary>Create Project from a project type (Beta 12 TASK-055).</summary>
public sealed class CreateProjectFlow(CliSession session, ProjectFlowsFactory flows)
{
    public void Run()
    {
        _ = flows;
        session.Console.WriteStatus("Create Project is not built yet.");
    }
}
