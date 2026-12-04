namespace DevCraft.Cli.Menus;

/// <summary>A main menu entry whose package is not built yet. It never falls back to a legacy store.</summary>
public sealed class PlaceholderSection : ICliSection
{
    public const string Message = "Available later in this release.";

    public void Run(CliSession session)
    {
        session.Console.WriteStatus(Message);
        session.Console.WaitForEnter("Press Enter to return to the menu");
    }
}
