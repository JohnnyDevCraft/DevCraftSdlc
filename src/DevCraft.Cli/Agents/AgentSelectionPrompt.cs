using DevCraft.Core.Configuration;
using DevCraft.Core.Domain;

namespace DevCraft.Cli.Agents;

/// <summary>
/// Picks an active Agent System, model and thinking level from the service, offering first the last Assist agent, then
/// the built-in agent, as the UI does (Beta 12 TASK-015, R5.4).
/// </summary>
public sealed class AgentSelectionPrompt(IConsoleInteraction console)
{
    public const string DefaultLevel = "(system default)";

    public AgentChoice? Choose(IReadOnlyList<AgentSystem> systems, AppConfig settings, string title = "Which agent should run this?")
    {
        List<AgentSystem> active = systems.Where(s => s.Active).OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase).ToList();
        if (active.Count == 0)
        {
            console.WriteStatus("No active agent system is configured. Set one up under Agents > Agent Systems.");
            return null;
        }

        BuiltInAgentSettings preferred = PreferredOf(settings, active);
        AgentSystem system = PickSystem(active, preferred, title);
        bool preferredSystem = string.Equals(system.Name, preferred.System, StringComparison.OrdinalIgnoreCase);

        List<AgentSystemModel> models = system.Models.Where(m => m.Active).ToList();
        string? model = null;
        if (models.Count > 0)
        {
            AgentSystemModel? first = preferredSystem ? models.FirstOrDefault(m => m.Value == preferred.Model) : null;
            List<AgentSystemModel> ordered = first is null ? models : [first, .. models.Where(m => m != first)];
            string label = console.Select($"Model for {system.Name}", ordered.Select(Label).ToList());
            model = ordered.First(m => Label(m) == label).Value;
        }

        List<AgentThinkingLevel> levels = system.ThinkingLevels.Where(t => t.Active).ToList();
        string? level = null;
        if (levels.Count > 0)
        {
            AgentThinkingLevel? first = preferredSystem ? levels.FirstOrDefault(t => t.Value == preferred.ThinkingLevel) : null;
            List<string> choices = first is null
                ? [DefaultLevel, .. levels.Select(Label)]
                : [Label(first), DefaultLevel, .. levels.Where(t => t != first).Select(Label)];
            string label = console.Select($"Thinking level for {system.Name}", choices);
            level = levels.FirstOrDefault(t => Label(t) == label)?.Value;
        }

        return new AgentChoice(system, model, level);
    }

    private static BuiltInAgentSettings PreferredOf(AppConfig settings, IReadOnlyList<AgentSystem> active)
    {
        bool Known(BuiltInAgentSettings agent) =>
            !string.IsNullOrWhiteSpace(agent.System) && active.Any(s => string.Equals(s.Name, agent.System, StringComparison.OrdinalIgnoreCase));

        return Known(settings.Assist.LastAgent) ? settings.Assist.LastAgent
            : Known(settings.BuiltInAgents) ? settings.BuiltInAgents
            : new BuiltInAgentSettings();
    }

    private AgentSystem PickSystem(List<AgentSystem> active, BuiltInAgentSettings preferred, string title)
    {
        AgentSystem? first = active.FirstOrDefault(s => string.Equals(s.Name, preferred.System, StringComparison.OrdinalIgnoreCase));
        List<AgentSystem> ordered = first is null ? active : [first, .. active.Where(s => s != first)];
        string answer = console.Select(title, ordered.Select(s => s.Name).ToList());
        return ordered.First(s => s.Name == answer);
    }

    private static string Label(AgentSystemModel model) =>
        model.Name == model.Value || string.IsNullOrWhiteSpace(model.Name) ? model.Value : $"{model.Value} ({model.Name})";

    private static string Label(AgentThinkingLevel level) =>
        level.Name == level.Value || string.IsNullOrWhiteSpace(level.Name) ? level.Value : $"{level.Value} ({level.Name})";
}
