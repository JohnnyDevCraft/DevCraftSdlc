using DevCraft.Cli.Menus;

namespace DevCraft.Cli.WorkItems;

/// <summary>Main menu > Work Items (Beta 12 TASK-033, R3.1).</summary>
public sealed class WorkItemsMenu : ICliSection
{
    public const string ListEntry = "List Work Items";
    public const string CreateEntry = "Create Work Item";
    public const string ImportEntry = "Import from URL";
    public const string Back = "Back";

    public static readonly IReadOnlyList<string> Entries = [ListEntry, CreateEntry, ImportEntry, Back];

    public void Run(CliSession session)
    {
        while (true)
        {
            switch (session.Console.Select(MainMenu.WorkItems, Entries))
            {
                case ListEntry:
                    new WorkItemListScreen(session).Show();
                    break;
                case CreateEntry:
                    if (new WorkItemEditor(session).Create() is { } id)
                    {
                        new WorkItemDetailScreen(session).Show(id);
                    }

                    break;
                case ImportEntry:
                    new WorkItemImportFromUrl(session).Run();
                    break;
                default:
                    return;
            }
        }
    }
}
