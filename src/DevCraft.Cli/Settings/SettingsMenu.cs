using DevCraft.Cli.Menus;
using DevCraft.Core.Api;
using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Automation;

namespace DevCraft.Cli.Settings;

/// <summary>
/// Main menu > DevCraft Settings (Beta 12 Package 8, R8): the service settings, service control and log, rescans,
/// desktop instructions, the imports, Trello, DevCraft Manager (WI-128), DevCraft Announce (WI-140) and Edit Soul. Settings are saved through the API
/// only; no screen here writes the profile <c>configure.json</c> (TASK-095).
/// </summary>
public sealed class SettingsMenu(SettingsDependencies dependencies) : ICliSection
{
    public const string EditSettings = "Edit Settings";
    public const string Service = "Service Control";
    public const string ServiceLog = "Service Log";
    public const string RescanAgents = "Rescan Agents";
    public const string RescanTerminals = "Rescan Terminals and VS Code";
    public const string DesktopInstructions = "Desktop Agent Instructions";
    public const string ImportLibraryFolder = "Import Existing Library";
    public const string ImportLibraryUrl = "Import Library from URL";
    public const string ImportSituationLogs = "Import Situational Awareness Logs";
    public const string Trello = "Trello";
    public const string Manager = "DevCraft Manager";
    public const string Announce = "DevCraft Announce";
    public const string EditSoul = "Edit Soul";
    public const string Back = "Back";

    public static readonly IReadOnlyList<string> Entries =
    [
        EditSettings, Service, ServiceLog, RescanAgents, RescanTerminals, DesktopInstructions,
        ImportLibraryFolder, ImportLibraryUrl, ImportSituationLogs, Trello, Manager, Announce, EditSoul, Back,
    ];

    public SettingsMenu()
        : this(SettingsDependencies.Production())
    {
    }

    public void Run(CliSession session)
    {
        while (true)
        {
            session.Console.ShowMenuShell();
            string choice = session.Console.Select(MainMenu.Settings, Entries);
            switch (choice)
            {
                case EditSettings:
                    new SettingsEditor(session, dependencies.ServiceManager).Run();
                    break;
                case Service:
                    new ServiceControlScreen(session, dependencies.ServiceManager).Run();
                    break;
                case ServiceLog:
                    new ServiceLogBrowser(session).Run();
                    break;
                case RescanAgents:
                    Rescan(session);
                    break;
                case RescanTerminals:
                    Terminals(session);
                    break;
                case DesktopInstructions:
                    new AgentInstructionsScreen(session).Run();
                    break;
                case ImportLibraryFolder:
                    session.Screens.ImportLibraryFolder(session);
                    break;
                case ImportLibraryUrl:
                    session.Screens.ImportLibraryUrl(session);
                    break;
                case ImportSituationLogs:
                    session.Screens.ImportSituationLogs(session);
                    break;
                case Trello:
                    new TrelloScreen(session, dependencies.Browser, dependencies.SignInWait).Run();
                    break;
                case Manager:
                    new ManagerScreen(session, dependencies.Browser, dependencies.SignInWait).Run();
                    break;
                case Announce:
                    new AnnounceScreen(session).Run();
                    break;
                case EditSoul:
                    SoulEditCommand.Run(dependencies.Context(), session.Console);
                    break;
                default:
                    return;
            }
        }
    }

    /// <summary>The UI's rescan message: <c>Found: a, b · Missing: c</c>.</summary>
    private static void Rescan(CliSession session)
    {
        ApiResult<AgentScanResult> scanned = session.Call(ct => session.Client.RescanAgentSystemsAsync(ct));
        if (!scanned.IsSuccess || scanned.Value is null)
        {
            session.Report(scanned);
            return;
        }

        string found = scanned.Value.Found.Count > 0 ? string.Join(", ", scanned.Value.Found) : "none";
        string missing = scanned.Value.Missing.Count > 0 ? $" · Missing: {string.Join(", ", scanned.Value.Missing)}" : "";
        session.Console.WriteStatus($"Found: {found}{missing}");
    }

    /// <summary>The service discovers terminals and VS Code installs on every call, so reading them again is the rescan.</summary>
    private static void Terminals(CliSession session)
    {
        ApiResult<TerminalsResponse> terminals = session.Call(ct => session.Client.GetTerminalsAsync(ct));
        if (!terminals.IsSuccess || terminals.Value is null)
        {
            session.Report(terminals);
            return;
        }

        TerminalsResponse found = terminals.Value;
        List<TerminalInfo> available = [.. found.Terminals.Where(t => t.Available)];
        session.Console.WriteStatus(available.Count == 0
            ? $"No terminals found on {found.Platform}."
            : $"Installed terminals on {found.Platform}: {string.Join(", ", available.Select(TerminalLabel.For))}.");
        session.Console.WriteStatus($"Platform default: {found.Default ?? "(none)"}. Selected: {(string.IsNullOrWhiteSpace(found.Selected) ? "platform default" : found.Selected)}.");

        // One Rescan for both lists, like the UI (WI-143 R1.7).
        ApiResult<DevCraft.Core.Launching.EditorListing> editors = session.Call(ct => session.Client.GetEditorsAsync(ct));
        if (!editors.IsSuccess || editors.Value is null)
        {
            session.Report(editors);
            return;
        }

        session.Console.WriteStatus(TerminalLabel.Editors(editors.Value));
    }
}
