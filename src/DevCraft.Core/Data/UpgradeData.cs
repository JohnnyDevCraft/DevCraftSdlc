using Microsoft.EntityFrameworkCore;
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

    /// <summary>
    /// Schema 13 (WI-132 TASK-045): gives every Feature's log its sequence (undated entries first, then by date, ties by
    /// ID), the served content length, and the iteration where the history proves it, which also sets the Feature's own
    /// iteration (D8). Only Features with unnumbered entries are touched, so a rerun changes nothing. Writes only the new
    /// columns.
    /// </summary>
    public static void BackfillLogs(DevCraftDbContext context)
    {
        var featureIds = context.FeatureLogs.Where(l => l.Sequence == 0).Select(l => l.FeatureId).Distinct().ToList();
        foreach (var featureId in featureIds)
        {
            var feature = context.Features.Where(f => f.Id == featureId).Select(f => new { f.Status }).Single();
            var logs = context.FeatureLogs.Where(l => l.FeatureId == featureId)
                .Select(l => new { l.Id, l.Type, l.Status, l.LogDate, l.Content, l.Origin })
                .AsEnumerable()
                .OrderBy(l => l.LogDate.HasValue)
                .ThenBy(l => l.LogDate)
                .ThenBy(l => l.Id)
                .ToList();
            var derived = Workflow.IterationDeriver.Derive(
                logs.Select(l => new Workflow.IterationDeriver.Entry(l.Type, l.Status, l.LogDate)).ToList(), feature.Status);
            for (var i = 0; i < logs.Count; i++)
            {
                var id = logs[i].Id;
                long sequence = i + 1;
                var length = Retrieval.LogText.Served(logs[i].Content, logs[i].Origin).Length;
                var iteration = derived?.Entries[i];
                context.FeatureLogs.Where(l => l.Id == id).ExecuteUpdate(s => s
                    .SetProperty(l => l.Sequence, sequence)
                    .SetProperty(l => l.ContentLength, length)
                    .SetProperty(l => l.Iteration, iteration));
            }

            if (derived?.Current is { } current)
            {
                context.Features.Where(f => f.Id == featureId).ExecuteUpdate(s => s.SetProperty(f => f.Iteration, current));
            }
        }
    }
}
