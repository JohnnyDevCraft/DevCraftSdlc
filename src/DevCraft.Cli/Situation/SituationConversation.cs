using DevCraft.Cli.Agents;
using DevCraft.Cli.Menus;

namespace DevCraft.Cli.Situation;

/// <summary>
/// Situational Conversation (TASK-084): an interactive agent in this terminal, prompted from API data and the service's
/// agent instructions. Refuses while <c>Situation.Enabled</c> is false.
/// </summary>
public sealed class SituationConversation(CliSession session, InteractiveAgentLauncher launcher)
{
    public const string Disabled = "Situational awareness is disabled. Turn it on under DevCraft Settings to use the Situational Conversation.";

    public void Run()
    {
        var settings = session.Call(ct => session.Client.GetSettingsAsync(ct));
        if (!settings.IsSuccess)
        {
            session.Report(settings);
            return;
        }

        if (!settings.Value!.Situation.Enabled)
        {
            session.Console.WriteStatus(Disabled);
            return;
        }

        var instructions = session.Call(ct => session.Client.GetAgentInstructionsAsync(ct));
        var people = session.Call(ct => session.Client.GetPeopleAsync(ct));
        var entries = session.Call(ct => session.Client.GetLogEntriesAsync(cancellationToken: ct));
        var summaries = session.Call(ct => session.Client.GetSummariesAsync(cancellationToken: ct));
        Core.Api.ApiResult? failed = new Core.Api.ApiResult[] { instructions, people, entries, summaries }.FirstOrDefault(r => !r.IsSuccess);
        if (failed is not null)
        {
            session.Report(failed);
            return;
        }

        var systems = session.Call(ct => session.Client.GetAgentSystemsAsync(ct));
        if (!systems.IsSuccess)
        {
            session.Report(systems);
            return;
        }

        AgentChoice? choice = new AgentSelectionPrompt(session.Console).Choose(systems.Value ?? [], settings.Value, "Which agent should you talk with?");
        if (choice is null)
        {
            return;
        }

        string prompt = SituationConversationPromptBuilder.Build(instructions.Value?.Text ?? "", people.Value ?? [], entries.Value ?? [], summaries.Value ?? []);
        launcher.Launch(choice, prompt, session.LaunchDirectory);
    }
}
