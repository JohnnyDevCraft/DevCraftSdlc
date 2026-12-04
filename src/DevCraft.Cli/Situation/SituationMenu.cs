using DevCraft.Cli.Agents;
using DevCraft.Cli.Assist;
using DevCraft.Cli.Menus;
using DevCraft.Core.Automation;

namespace DevCraft.Cli.Situation;

/// <summary>
/// Main menu > Situational Awareness (TASK-079): people, log entries, summaries, the conversation (only while
/// <c>Situation.Enabled</c>) and AI Assist on the whole situation.
/// </summary>
public sealed class SituationMenu(CliSession session, InteractiveAgentLauncher? launcher, IRunFollowWaiter? waiter = null)
{
    public const string ManagePeople = "Manage People";
    public const string ManageLogEntries = "Manage Log Entries";
    public const string ManageSummaries = "Manage Summaries";
    public const string Conversation = "Situational Conversation";
    public const string Back = "Back";

    public void Run()
    {
        while (true)
        {
            var settings = session.Call(ct => session.Client.GetSettingsAsync(ct));
            if (!settings.IsSuccess)
            {
                session.Report(settings);
                return;
            }

            bool enabled = settings.Value!.Situation.Enabled;
            List<string> choices = enabled
                ? [ManagePeople, ManageLogEntries, ManageSummaries, Conversation, AssistAction.Label, Back]
                : [ManagePeople, ManageLogEntries, ManageSummaries, AssistAction.Label, Back];
            switch (session.Console.Select("Situational Awareness", choices))
            {
                case ManagePeople:
                    new PeopleScreen(session).Run();
                    break;
                case ManageLogEntries:
                    new LogEntriesScreen(session).Run();
                    break;
                case ManageSummaries:
                    new SummariesScreen(session, waiter: waiter).Run();
                    break;
                case Conversation:
                    new SituationConversation(session, launcher ?? ProductionLauncher(session)).Run();
                    break;
                case AssistAction.Label:
                    new AssistAction(session).Run(AssistTargetType.Situation, null);
                    break;
                default:
                    return;
            }
        }
    }

    private static InteractiveAgentLauncher ProductionLauncher(CliSession session)
    {
        var shell = new OperatorShell(session.Call(ct => session.Client.GetSettingsAsync(ct)).Value?.Shell.Executable);
        return new InteractiveAgentLauncher(new ShellInteractiveProcessRunner(shell), shell, session.Console);
    }
}
