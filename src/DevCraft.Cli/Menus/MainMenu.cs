namespace DevCraft.Cli.Menus;

/// <summary>The main menu, in the approved order, from any directory (Beta 12 TASK-012, R1.1, R1.2).</summary>
public sealed class MainMenu(CliSession session, IReadOnlyDictionary<string, ICliSection>? sections = null)
{
    public const string Board = "Board";
    public const string WorkItems = "Work Items";
    public const string Projects = "Projects";
    public const string RepositoryGroups = "Repository Groups";
    public const string Agents = "Agents";
    public const string Library = "Library";
    public const string SituationalAwareness = "Situational Awareness";
    public const string Settings = "DevCraft Settings";
    public const string Exit = "Exit";

    public static readonly IReadOnlyList<string> Entries =
        [Board, WorkItems, Projects, RepositoryGroups, Agents, Library, SituationalAwareness, Settings, Exit];

    private readonly IReadOnlyDictionary<string, ICliSection> _sections = sections ?? Production(session);

    private static IReadOnlyDictionary<string, ICliSection> Production(CliSession session)
    {
        MainMenuSections.Wire(session.Screens);
        return MainMenuSections.Create();
    }

    public void Run()
    {
        while (true)
        {
            CliManagerAlert.Refresh(session.Client);
            session.Console.ShowMenuShell();
            string choice = session.Console.Select("DevCraft", Entries);
            if (choice == Exit)
            {
                return;
            }

            try
            {
                RunEntry(choice);
            }
            catch (Exception exception) when (exception is not CliExitException)
            {
                // Last resort (review B2): an unexpected error ends the section, not the CLI session.
                session.Console.WriteStatus($"{choice} stopped because of an unexpected error: {exception.Message}");
            }
        }
    }

    public void RunEntry(string entry) =>
        (_sections.TryGetValue(entry, out ICliSection? section) ? section : new PlaceholderSection()).Run(session);
}
