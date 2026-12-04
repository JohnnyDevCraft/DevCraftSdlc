using DevCraft.Cli.Menus;

namespace DevCraft.Cli.Projects;

/// <summary>
/// Main menu > Projects. In global scope: the project list, Create Project and the Version 1 import. In project scope
/// it opens straight into that project (R1.5, R4.7).
/// </summary>
public sealed class ProjectsSection(ProjectFlowsFactory flows) : ICliSection
{
    public const string CreateProject = "Create Project";
    public const string ImportV1 = "Import Version 1 Projects";
    public const string Back = "Back";

    public void Run(CliSession session)
    {
        if (!session.Scope.IsGlobal)
        {
            new ProjectsMenu(session, flows).Run();
            return;
        }

        while (true)
        {
            switch (session.Console.Select(MainMenu.Projects, [ProjectsMenu.Title, CreateProject, ImportV1, Back]))
            {
                case ProjectsMenu.Title:
                    new ProjectsMenu(session, flows).Run();
                    break;
                case CreateProject:
                    new CreateProjectFlow(session, flows).Run();
                    break;
                case ImportV1:
                    new ProjectImportV1Action(session).Run();
                    break;
                default:
                    return;
            }
        }
    }
}
