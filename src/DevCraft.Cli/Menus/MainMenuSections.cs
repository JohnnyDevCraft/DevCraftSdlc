using DevCraft.Cli.Settings;
using DevCraft.Cli.Situation;

namespace DevCraft.Cli.Menus;

/// <summary>Which screen each main menu entry opens, and the cross-package screens. Each package adds its own lines.</summary>
public static class MainMenuSections
{
    public static IReadOnlyDictionary<string, ICliSection> Create() => new Dictionary<string, ICliSection>
    {
        [MainMenu.SituationalAwareness] = new SituationSection(),
        [MainMenu.Settings] = new SettingsMenu(),
    };

    public static void Wire(CliScreens screens)
    {
        screens.ImportSituationLogs = session => new SituationImportScreen(session).Run();
    }
}
