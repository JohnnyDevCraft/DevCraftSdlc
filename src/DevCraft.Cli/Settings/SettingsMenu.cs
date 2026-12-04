using DevCraft.Cli.Menus;

namespace DevCraft.Cli.Settings;

/// <summary>
/// Main menu > DevCraft Settings. Package 7 holds only Import Situational Awareness Logs here (TASK-085); Package 8
/// replaces this menu with the full one. Each entry opens a screen through <see cref="CliScreens"/>.
/// </summary>
public sealed class SettingsMenu : ICliSection
{
    public const string ImportSituationalAwarenessLogs = "Import Situational Awareness Logs";
    public const string Back = "Back";

    public void Run(CliSession session)
    {
        while (true)
        {
            switch (session.Console.Select("DevCraft Settings", [ImportSituationalAwarenessLogs, Back]))
            {
                case ImportSituationalAwarenessLogs:
                    session.Screens.ImportSituationLogs(session);
                    break;
                default:
                    return;
            }
        }
    }
}
