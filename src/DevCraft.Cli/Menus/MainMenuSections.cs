using DevCraft.Cli.Board;
using DevCraft.Cli.WorkItems;
using DevCraft.Cli.Settings;
using DevCraft.Cli.Situation;

namespace DevCraft.Cli.Menus;

/// <summary>Which screen each main menu entry opens, and the cross-package screens. Each package adds its own lines.</summary>
public static class MainMenuSections
{
    public static IReadOnlyDictionary<string, ICliSection> Create() => new Dictionary<string, ICliSection>
    {
        [MainMenu.Board] = new BoardScreen(FeatureTools.Production()),
        [MainMenu.WorkItems] = new WorkItemsMenu(),
        [MainMenu.Agents] = new Agents.AgentsMenu(),
        [MainMenu.Library] = new Library.LibraryMenu(),
        [MainMenu.Settings] = new Settings.SettingsMenu(),
        [MainMenu.SituationalAwareness] = new SituationSection(),
        [MainMenu.Projects] = new Projects.ProjectsSection(Projects.ProjectFlowsFactory.Production),
        [MainMenu.RepositoryGroups] = new RepoGroups.RepositoryGroupsSection(),
    };

    public static void Wire(CliScreens screens)
    {
        screens.OpenFeature = (session, id) => new FeatureDetailScreen(session, FeatureTools.Production()).Run(id);
        screens.OpenWorkItem = (session, id) => new WorkItemDetailScreen(session).Show(id);
        screens.ImportLibraryFolder = session => new Library.LibraryImportScreen(session).ImportFolder();
        screens.ImportLibraryUrl = session => new Library.LibraryImportScreen(session).ImportUrl();
        screens.ImportSituationLogs = session => new SituationImportScreen(session).Run();
        screens.OpenProject = (session, id) => new Projects.ProjectsMenu(session, Projects.ProjectFlowsFactory.Production).Open(id);
    }
}
