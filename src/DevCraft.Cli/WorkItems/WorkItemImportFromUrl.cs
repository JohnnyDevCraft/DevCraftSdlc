using DevCraft.Cli.Agents;
using DevCraft.Cli.Menus;
using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Configuration;
using DevCraft.Core.Domain;

namespace DevCraft.Cli.WorkItems;

/// <summary>
/// Work Items > Import from URL, as the UI's import dialog: tracker system, URL, then the agent system, model and
/// thinking level preselected from the built-in agent, sent as ids. The new Work Item opens from the returned id
/// (Beta 12 TASK-039, R3.9).
/// </summary>
public sealed class WorkItemImportFromUrl(CliSession session)
{
    public const string SystemTitle = "Tracker";
    public const string UrlPrompt = "Paste the Work Item's http or https URL";
    public const string AgentTitle = "Which agent should import it?";
    public const string AutomationNote = "Imported items start with automation None; change it under Edit.";
    public const string BadUrl = "Enter the Work Item's http or https URL. Nothing was imported.";
    public const string NoModel = "The chosen agent system has no active model. Nothing was imported.";

    public static readonly IReadOnlyList<string> Systems = [nameof(WorkItemSystem.ADO), nameof(WorkItemSystem.Jira), nameof(WorkItemSystem.Trello)];

    public void Run()
    {
        var system = Enum.Parse<WorkItemSystem>(session.Console.Select(SystemTitle, Systems));

        // A single URL prompt with no default is one of the allowed Ask uses (TASK-106).
        var url = session.Console.Ask(UrlPrompt).Trim();
        if (!WorkItemUrl.IsValid(url))
        {
            session.Console.WriteStatus(BadUrl);
            return;
        }

        var systems = session.Call(ct => session.Client.GetAgentSystemsAsync(ct));
        var settings = session.Call(ct => session.Client.GetSettingsAsync(ct));
        if (!systems.IsSuccess || !settings.IsSuccess)
        {
            session.Report(systems.IsSuccess ? settings : systems);
            return;
        }

        // The UI preselects the built-in agent here, not the last Assist agent.
        var preselect = new AppConfig { BuiltInAgents = settings.Value!.BuiltInAgents };
        if (new AgentSelectionPrompt(session.Console).Choose(systems.Value ?? [], preselect, AgentTitle) is not { } choice)
        {
            return;
        }

        var model = choice.System.Models.FirstOrDefault(m => m.Active && m.Value == choice.Model);
        if (model is null)
        {
            session.Console.WriteStatus(NoModel);
            return;
        }

        var level = choice.System.ThinkingLevels.FirstOrDefault(t => t.Active && t.Value == choice.ThinkingLevel);
        var result = session.Call(ct => session.Client.ImportWorkItemFromUrlAsync(new ImportUrlRequest(system, url, choice.System.Id, model.Id, level?.Id), ct));
        if (!result.IsSuccess || result.Value is null)
        {
            session.Report(result);
            return;
        }

        session.Console.WriteStatus(AutomationNote);
        session.Screens.OpenWorkItem(session, result.Value.WorkItemId);
    }
}
