using DevCraft.Core.Domain;

namespace DevCraft.Cli.Agents;

/// <summary>A configured Agent System with the model and thinking level values to run it with.</summary>
public sealed record AgentChoice(AgentSystem System, string? Model, string? ThinkingLevel)
{
    /// <summary>The service's built-in agent (settings <c>builtInAgents</c>), or null when it is not configured.</summary>
    public static AgentChoice? BuiltIn(DevCraft.Core.Configuration.AppConfig settings, IReadOnlyList<AgentSystem> systems)
    {
        AgentSystem? system = systems.FirstOrDefault(s => s.Active && string.Equals(s.Name, settings.BuiltInAgents.System, StringComparison.OrdinalIgnoreCase))
                              ?? systems.FirstOrDefault(s => s.Active);
        if (system is null)
        {
            return null;
        }

        bool configured = string.Equals(system.Name, settings.BuiltInAgents.System, StringComparison.OrdinalIgnoreCase);
        string? model = configured && settings.BuiltInAgents.Model.Length > 0 ? settings.BuiltInAgents.Model : system.Models.FirstOrDefault(m => m.Active)?.Value;
        string? level = configured && settings.BuiltInAgents.ThinkingLevel.Length > 0 ? settings.BuiltInAgents.ThinkingLevel : null;
        return new AgentChoice(system, model, level);
    }
}
