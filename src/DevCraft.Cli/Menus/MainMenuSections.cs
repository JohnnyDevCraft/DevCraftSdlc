namespace DevCraft.Cli.Menus;

/// <summary>Which screen each main menu entry opens, and the cross-package screens. Each package adds its own lines.</summary>
public static class MainMenuSections
{
    public static IReadOnlyDictionary<string, ICliSection> Create() => new Dictionary<string, ICliSection>
    {
        [MainMenu.Agents] = new Agents.AgentsMenu(),
    };

    public static void Wire(CliScreens screens)
    {
    }
}
