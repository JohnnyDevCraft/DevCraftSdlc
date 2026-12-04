namespace DevCraft.Cli.Menus;

/// <summary>Which screen each main menu entry opens, and the cross-package screens. Each package adds its own lines.</summary>
public static class MainMenuSections
{
    public static IReadOnlyDictionary<string, ICliSection> Create() => new Dictionary<string, ICliSection>
    {
        [MainMenu.Projects] = new Projects.ProjectsSection(Projects.ProjectFlowsFactory.Production),
        [MainMenu.RepositoryGroups] = new RepoGroups.RepositoryGroupsSection(),
    };

    public static void Wire(CliScreens screens)
    {
        screens.OpenProject = (session, id) => new Projects.ProjectsMenu(session, Projects.ProjectFlowsFactory.Production).Open(id);
    }
}
