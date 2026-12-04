namespace DevCraft.Cli.Menus;

/// <summary>Which screen each main menu entry opens. Each package adds its own entry here.</summary>
public static class MainMenuSections
{
    public static IReadOnlyDictionary<string, ICliSection> Create() => new Dictionary<string, ICliSection>
    {
    };
}
