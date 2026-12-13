using DevCraft.Core.Automation;
using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using DevCraft.Core.Workflow.AutoMerge;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Core.Workflow;

/// <summary>FindAgent from the spec: the Project's agent for the status, else the global one (AG-3).</summary>
public static class AgentSelector
{
    public static Agent? Find(DevCraftDbContext db, Feature feature) => Find(db, feature.ProjectId, feature.Status);

    public static Agent? Find(DevCraftDbContext db, Guid projectId, FeatureStatus status) =>
        ProjectThenGlobal(db, projectId, db.Agents.Where(a => a.Role == AgentRole.Step && a.Status == status));

    /// <summary>The Build &amp; Test agent: the Project's, else the global one, else the built-in settings; null when nothing resolves (WI-145 R32).</summary>
    public static BuildTestAgent? BuildTest(DevCraftDbContext db, Guid projectId, BuiltInAgentChoice? builtIn)
    {
        if (ProjectThenGlobal(db, projectId, db.Agents.Where(a => a.Role == AgentRole.BuildTest)) is { } agent)
        {
            return new BuildTestAgent(agent, agent.System, agent.Model.Value, agent.ThinkingLevel?.Value);
        }

        return builtIn is not null && BuiltInSystem(db, builtIn) is { } system
            ? new BuildTestAgent(null, system, builtIn.Model, builtIn.ThinkingLevel)
            : null;
    }

    /// <summary>The active agent system the built-in settings name, by name or executable.</summary>
    public static AgentSystem? BuiltInSystem(DevCraftDbContext db, BuiltInAgentChoice choice) =>
        db.AgentSystems.Where(s => s.Active).AsEnumerable()
            .FirstOrDefault(s => string.Equals(s.Name, choice.System, StringComparison.OrdinalIgnoreCase)
                                 || string.Equals(s.Executable, choice.System, StringComparison.OrdinalIgnoreCase));

    private static Agent? ProjectThenGlobal(DevCraftDbContext db, Guid projectId, IQueryable<Agent> agents)
    {
        var candidates = agents
            .Include(a => a.System)
            .Include(a => a.Model)
            .Include(a => a.ThinkingLevel)
            .Where(a => a.ProjectId == projectId || a.ProjectId == null)
            .ToList();
        return candidates.FirstOrDefault(a => a.ProjectId == projectId) ?? candidates.FirstOrDefault(a => a.ProjectId == null);
    }

    /// <summary>Active review agents that apply to the Project: its own plus the global ones.</summary>
    public static List<ReviewAgent> ReviewAgentsFor(DevCraftDbContext db, Guid projectId) =>
        db.ReviewAgents
            .Include(a => a.System)
            .Include(a => a.Model)
            .Include(a => a.ThinkingLevel)
            .Where(a => a.Active && (a.ProjectId == null || a.ProjectId == projectId))
            .OrderBy(a => a.Name)
            .ToList();
}
