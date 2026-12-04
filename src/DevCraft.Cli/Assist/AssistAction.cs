using DevCraft.Cli.Agents;
using DevCraft.Cli.Menus;
using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Automation;

namespace DevCraft.Cli.Assist;

/// <summary>
/// AI Assist from any screen, the same call the UI's Assist button makes: a required question, then the agent system
/// name and model and thinking level values (Beta 12 TASK-026, TASK-105, R2.7, R7.16).
/// </summary>
public sealed class AssistAction(CliSession session)
{
    public const string Label = "AI Assist";

    public void Run(AssistTargetType type, Guid? targetId)
    {
        string question = session.Console.Ask("What should the agent help with?").Trim();
        if (question.Length == 0)
        {
            session.Console.WriteStatus("A question is required; nothing was launched.");
            return;
        }

        var systems = session.Call(ct => session.Client.GetAgentSystemsAsync(ct));
        var settings = session.Call(ct => session.Client.GetSettingsAsync(ct));
        if (!systems.IsSuccess || !settings.IsSuccess)
        {
            session.Report(systems.IsSuccess ? settings : systems);
            return;
        }

        AgentChoice? choice = new AgentSelectionPrompt(session.Console).Choose(systems.Value ?? [], settings.Value!, "Which agent should assist?");
        if (choice is null)
        {
            return;
        }

        var result = session.Call(ct => session.Client.LaunchAssistAsync(
            new AssistLaunchRequest(type.ToString(), targetId, choice.System.Name, choice.Model, choice.ThinkingLevel, question), ct));
        session.Report(result, "AI Assist opened in a new terminal window.");
    }
}
