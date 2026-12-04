using DevCraft.Cli.Board;

namespace DevCraft.Cli.Menus;

/// <summary>Which screen each main menu entry opens, and the cross-package screens. Each package adds its own lines.</summary>
public static class MainMenuSections
{
    public static IReadOnlyDictionary<string, ICliSection> Create() => new Dictionary<string, ICliSection>
    {
        [MainMenu.Board] = new BoardScreen(FeatureTools.Production()),
    };

    public static void Wire(CliScreens screens)
    {
        screens.OpenFeature = (session, id) => new FeatureDetailScreen(session, FeatureTools.Production()).Run(id);
    }
}
