using DevCraft.Core.Automation;
using DevCraft.Core.Domain;

namespace DevCraft.Core.Data;

/// <summary>One-time data fixes run by <see cref="SchemaUpgrader"/>. EF queries, so they work on every provider.</summary>
internal static class UpgradeData
{
    /// <summary>
    /// Clears the working copy of open Features nobody is working on: a manual Work Item, Run not pressed, no agent
    /// running or ever run, and no branch. Imported Version 1 Features were given copies this way (AFC-10a).
    /// </summary>
    public static void ReleaseIdleCopies(DevCraftDbContext context)
    {
        var idle = context.Features
            .Where(f => f.RepoId != null && !f.RunRequested && !f.IsActive
                        && f.Status != FeatureStatus.Complete && f.Status != FeatureStatus.Canceled
                        && f.WorkItem.AutomationLevel == AutomationLevel.None
                        && (f.Branch == null || f.Branch == "")
                        && !context.AgentRuns.Any(r => r.FeatureId == f.Id))
            .ToList();
        foreach (var feature in idle)
        {
            feature.RepoId = null;
        }

        context.SaveChanges();
    }

    /// <summary>
    /// Moves the Projects of every stored Work Init plan into the Work Item's Project list (added by agent, writes as
    /// planned, skipping Projects already linked) and rewrites the plan as Features only (AFC-8c, ANALYSIS-001).
    /// </summary>
    public static void MovePlanProjects(DevCraftDbContext context)
    {
        foreach (var item in context.WorkItems.Where(w => w.InitPlan != null).ToList())
        {
            WorkInitPlan? plan;
            try
            {
                plan = WorkInitPlan.FromJson(item.InitPlan);
            }
            catch (System.Text.Json.JsonException)
            {
                continue;
            }

            if (plan?.Projects is null)
            {
                continue;
            }

            var linked = context.WorkItemProjects.Where(p => p.WorkItemId == item.Id).Select(p => p.ProjectId).ToHashSet();
            var written = plan.Features.Select(f => f.ProjectId).ToHashSet();
            foreach (var project in plan.Projects.Where(p => !linked.Contains(p.ProjectId)).DistinctBy(p => p.ProjectId))
            {
                context.WorkItemProjects.Add(new WorkItemProject
                {
                    WorkItemId = item.Id,
                    ProjectId = project.ProjectId,
                    Writes = project.Writes || written.Contains(project.ProjectId),
                    AddedBy = ProjectLinkSource.Agent,
                });
            }

            item.InitPlan = WorkInitPlan.Of(plan.Features).ToJson();
        }

        context.SaveChanges();
    }
}
