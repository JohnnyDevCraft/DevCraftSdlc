using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Core.Automation;

/// <summary>How the last WorkItem Init run of a Work Item ended, for offering an interactive rerun.</summary>
public sealed record WorkInitFailure(Guid RunId, bool AuthRequired, bool Interactive)
{
    /// <summary>The run payload a Work Init run stores when the agent reported that the tracker needs a sign-in.</summary>
    public const string AuthRequiredPayload = """{"authRequired":true}""";

    /// <summary>The last Init run when it failed and nothing has replaced it; otherwise null.</summary>
    public static WorkInitFailure? Last(DevCraftDbContext db, WorkItem item)
    {
        if (item.InitPlan != null || item.Status is not (WorkItemStatus.Unapproved or WorkItemStatus.Ready))
        {
            return null;
        }

        var runs = db.AgentRuns.AsNoTracking().Where(r => r.WorkItemId == item.Id && r.Kind == AgentRunKind.WorkInit);
        if (runs.Any(r => r.EndedAt == null && !r.Reported))
        {
            return null; // an Init run is still working
        }

        var last = runs.OrderByDescending(r => r.ReportedAt ?? r.EndedAt ?? r.StartedAt).FirstOrDefault();
        if (last is null || last.Outcome is not (AgentRunOutcome.Failed or AgentRunOutcome.TimedOut))
        {
            return null;
        }

        return new WorkInitFailure(last.Id, last.Payload == AuthRequiredPayload, last.Interactive);
    }
}
