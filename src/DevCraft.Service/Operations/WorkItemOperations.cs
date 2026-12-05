using DevCraft.Core;
using DevCraft.Core.Workflow;

namespace DevCraft.Service.Operations;

/// <summary>
/// The operator's Work Item actions, shared by the Local DevCraft API and the Manager directive executor (WI-128 TASK-034,
/// R27). Ready and Rerun Init wake the loop; dismissing an error only notifies the board, as before.
/// </summary>
public sealed class WorkItemOperations(OperationRunner runner, TickCoordinator coordinator, EventHub events)
{
    /// <summary>An unknown Work Item fails the workflow rule (409), as the endpoint always did.</summary>
    public async Task<OperationResult> MarkReadyAsync(Guid workItemId, OperationContext context, CancellationToken cancellationToken = default)
    {
        var result = await runner.RunAsync(context,
            db => new OperationResult(new WorkItemWorkflow(db, SystemClock.Instance).MarkReady(workItemId)), cancellationToken);
        return Notify(workItemId, result, wakeLoop: true);
    }

    /// <summary>Discards a plan waiting for a Repo Group so WorkItem Init runs again (CL-007).</summary>
    public async Task<OperationResult> RerunInitAsync(Guid workItemId, OperationContext context, CancellationToken cancellationToken = default)
    {
        var result = await runner.RunAsync(context,
            db => new OperationResult(new WorkItemWorkflow(db, SystemClock.Instance).RerunInit(workItemId)), cancellationToken);
        return Notify(workItemId, result, wakeLoop: true);
    }

    /// <summary>Hides the error shown on Work Item detail, only when it is still the current one (WI-4 R2.2, R2.3).</summary>
    public async Task<OperationResult> DismissErrorAsync(Guid workItemId, DateTime? errorAt, OperationContext context, CancellationToken cancellationToken = default)
    {
        var result = await runner.RunAsync(context, db => db.WorkItems.Any(w => w.Id == workItemId)
            ? new OperationResult(new WorkItemWorkflow(db, SystemClock.Instance).DismissError(workItemId, errorAt))
            : OperationResult.NotFound("Work Item"), cancellationToken);
        return Notify(workItemId, result, wakeLoop: false);
    }

    private OperationResult Notify(Guid workItemId, OperationResult result, bool wakeLoop)
    {
        if (result.Result.Ok)
        {
            events.Publish("workitem", workItemId);
            if (wakeLoop)
            {
                coordinator.Trigger();
            }
        }

        return result;
    }
}
