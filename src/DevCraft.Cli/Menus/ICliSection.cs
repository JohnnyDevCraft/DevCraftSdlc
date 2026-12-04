namespace DevCraft.Cli.Menus;

/// <summary>One entry of the main menu.</summary>
public interface ICliSection
{
    void Run(CliSession session);
}
