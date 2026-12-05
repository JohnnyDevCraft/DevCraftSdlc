using DevCraft.Core.Data;
using DevCraft.Core.Domain;

namespace DevCraft.Core.Workflow;

/// <summary>Work Item status rules (WI-3, WI-5, CL-028, CL-032, AU-25).</summary>
public sealed class WorkItemWorkflow(DevCraftDbContext db, IClock clock)
{
    /// <summary>Ready needs at least one linked Project, however it is marked (CL-002).</summary>
    public const string NoProjects = "Link at least one Project before marking this Work Item Ready.";

    public WorkItem Create(WorkItem item)
    {
        item.Number = (db.WorkItems.Select(w => (int?)w.Number).Max() ?? 0) + 1;
        item.Status = WorkItemStatus.Unapproved;
        item.DateCreated = clock.UtcNow;
        db.WorkItems.Add(item);
        db.SaveChanges();
        return item;
    }

    public WorkflowResult MarkReady(Guid id)
    {
        var item = db.WorkItems.FirstOrDefault(w => w.Id == id);
        if (item is null || item.Status != WorkItemStatus.Unapproved)
        {
            return WorkflowResult.Fail("Only an Unapproved Work Item can be marked Ready.");
        }

        if (!db.WorkItemProjects.Any(p => p.WorkItemId == id))
        {
            return WorkflowResult.Fail(NoProjects);
        }

        item.Status = WorkItemStatus.Ready;
        db.SaveChanges();
        return WorkflowResult.Success;
    }

    /// <summary>Discards a plan waiting for a Repo Group so WorkItem Init runs again on the next pass (CL-007).</summary>
    public WorkflowResult RerunInit(Guid id)
    {
        var item = db.WorkItems.FirstOrDefault(w => w.Id == id);
        if (item is null || item.Status != WorkItemStatus.Ready || item.InitPlan is null)
        {
            return WorkflowResult.Fail("Init can be rerun only while the Work Item waits for a Repo Group.");
        }

        item.InitPlan = null;
        item.ClearError();
        db.SaveChanges();
        return WorkflowResult.Success;
    }

    /// <summary>
    /// Hides the current error, only when <paramref name="errorAt"/> names it (WI-4 R2.2, R2.3); a newer error is never
    /// hidden by a stale request.
    /// </summary>
    public WorkflowResult DismissError(Guid id, DateTime? errorAt)
    {
        var item = db.WorkItems.FirstOrDefault(w => w.Id == id);
        if (item is null)
        {
            return WorkflowResult.Fail("Work Item not found.");
        }

        if (item.LastError is null)
        {
            return WorkflowResult.Fail("There is no error to dismiss.");
        }

        var named = errorAt is { } at ? WorkItem.TruncateToMicroseconds(at) : (DateTime?)null;
        if (named?.Ticks != item.LastErrorAt?.Ticks)
        {
            return WorkflowResult.Fail("A newer error has been raised. Reload to see it.");
        }

        item.DismissError(clock.UtcNow);
        db.SaveChanges();
        return WorkflowResult.Success;
    }

    public WorkflowResult Cancel(Guid id)
    {
        var item = db.WorkItems.FirstOrDefault(w => w.Id == id);
        if (item is null || item.Status is WorkItemStatus.Complete or WorkItemStatus.Canceled)
        {
            return WorkflowResult.Fail("Only an open Work Item can be canceled.");
        }

        var features = new FeatureWorkflow(db, clock);
        foreach (var feature in db.Features.Where(f => f.WorkItemId == id).ToList()
                     .Where(f => FeatureLifecycle.IsOpen(f.Status)))
        {
            features.CancelLoaded(feature);
        }

        item.Status = WorkItemStatus.Canceled;
        item.DateCompleted = clock.UtcNow;
        db.SaveChanges();
        return WorkflowResult.Success;
    }

    /// <summary>Derives the Work Item status from its Features (WI-5).</summary>
    public void RollUp(Guid id)
    {
        var item = db.WorkItems.FirstOrDefault(w => w.Id == id);
        if (item is null)
        {
            return;
        }

        var statuses = db.Features.Where(f => f.WorkItemId == id).Select(f => f.Status).ToList();
        if (statuses.Count == 0)
        {
            return;
        }

        WorkItemStatus next;
        if (statuses.Any(s => s == FeatureStatus.Blocked))
        {
            next = WorkItemStatus.Blocked;
        }
        else if (statuses.All(s => !FeatureLifecycle.IsOpen(s)))
        {
            next = statuses.Any(s => s == FeatureStatus.Complete) ? WorkItemStatus.Complete : WorkItemStatus.Canceled;
        }
        else
        {
            next = WorkItemStatus.InProgress;
        }

        if (item.Status != next)
        {
            item.Status = next;
            item.DateCompleted = next is WorkItemStatus.Complete or WorkItemStatus.Canceled ? clock.UtcNow : null;
            db.SaveChanges();
        }
    }
}
