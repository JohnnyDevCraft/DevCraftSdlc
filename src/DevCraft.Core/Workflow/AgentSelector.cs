using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Core.Workflow;

/// <summary>FindAgent from the spec: the Project's agent for the status, else the global one (AG-3).</summary>
public static class AgentSelector
{
    public static Agent? Find(DevCraftDbContext db, Feature feature) => Find(db, feature.ProjectId, feature.Status);

    public static Agent? Find(DevCraftDbContext db, Guid projectId, FeatureStatus status)
    {
        var candidates = db.Agents
            .Include(a => a.System)
            .Include(a => a.Model)
            .Include(a => a.ThinkingLevel)
            .Where(a => a.Status == status && (a.ProjectId == projectId || a.ProjectId == null))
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
