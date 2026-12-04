using DevCraft.Cli.Agents;
using DevCraft.Cli.Menus;
using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Automation;

namespace DevCraft.Cli.Library;

/// <summary>
/// Main menu > Library (TASK-063, R6.1): the five kinds, the authoring conversations that save to the database
/// (TASK-065) and the two imports (TASK-068).
/// </summary>
public sealed class LibraryMenu(IInteractiveProcessRunner? runner = null, IShellRunner? shell = null) : ICliSection
{
    public const string ImportFolder = LibraryImportScreen.FolderTitle;
    public const string ImportUrl = "Import from URL";
    public const string Back = "Back";

    public static IReadOnlyList<string> Choices { get; } =
    [
        .. LibraryKindRoutes.All.Select(LibraryKindText.Plural),
        .. LibraryAuthoring.Actions.Select(a => a.Label),
        ImportFolder,
        ImportUrl,
        Back,
    ];

    private static readonly Dictionary<string, LibraryKind> Kinds = LibraryKindRoutes.All.ToDictionary(LibraryKindText.Plural, StringComparer.Ordinal);

    public void Run(CliSession session)
    {
        LibraryConversation conversation = new(session, runner, shell);
        while (true)
        {
            string answer = session.Console.Select("Library", Choices);
            if (Kinds.TryGetValue(answer, out LibraryKind kind))
            {
                new LibraryKindScreen(session, kind, conversation).Show();
                continue;
            }

            if (LibraryAuthoring.Actions.FirstOrDefault(a => a.Label == answer) is { Label: not null } action)
            {
                new LibraryAuthoring(session, conversation).Run(action.Kind, action.SkillName);
                continue;
            }

            switch (answer)
            {
                case ImportFolder:
                    new LibraryImportScreen(session).ImportFolder();
                    break;
                case ImportUrl:
                    new LibraryImportScreen(session).ImportUrl();
                    break;
                default:
                    return;
            }
        }
    }
}
