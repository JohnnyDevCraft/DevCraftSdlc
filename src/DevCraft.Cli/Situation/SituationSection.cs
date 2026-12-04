using DevCraft.Cli.Menus;

namespace DevCraft.Cli.Situation;

/// <summary>The main menu's Situational Awareness entry.</summary>
public sealed class SituationSection : ICliSection
{
    public void Run(CliSession session) => new SituationMenu(session, launcher: null).Run();
}
