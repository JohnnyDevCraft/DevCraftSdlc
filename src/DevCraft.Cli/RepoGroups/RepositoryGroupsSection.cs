using DevCraft.Cli.Menus;

namespace DevCraft.Cli.RepoGroups;

/// <summary>Main menu > Repository Groups: the groups (with details, rescan, reset and update) and the repositories (R4.1, R4.2).</summary>
public sealed class RepositoryGroupsSection : ICliSection
{
    public const string Repositories = "Repositories";
    public const string Back = "Back";

    public void Run(CliSession session)
    {
        while (true)
        {
            switch (session.Console.Select(MainMenu.RepositoryGroups, [RepoGroupsMenu.Title, Repositories, Back]))
            {
                case RepoGroupsMenu.Title:
                    new RepoGroupsMenu(session).Run();
                    break;
                case Repositories:
                    new ReposScreen(session).Run();
                    break;
                default:
                    return;
            }
        }
    }
}
