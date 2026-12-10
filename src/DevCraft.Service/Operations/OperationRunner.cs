using DevCraft.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Service.Operations;

/// <summary>Runs the database phase of a shared operation, with its <see cref="OperationContext.BeforeCommit"/> step.</summary>
public sealed class OperationRunner(IDbContextFactory<DevCraftDbContext> factory, TickCoordinator coordinator)
{
    /// <summary>
    /// Runs <paramref name="phase"/> on its own context, under the engine lock only when the context asks for it. Used by the
    /// operations that do not lock today.
    /// </summary>
    public async Task<OperationResult> RunAsync(OperationContext context, Func<DevCraftDbContext, OperationResult> phase, CancellationToken cancellationToken)
    {
        if (context.SerializeWithEngine)
        {
            return await coordinator.WithEngineAsync((_, db) => CommitAsync(db, context, () => phase(db), cancellationToken), cancellationToken);
        }

        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        return await CommitAsync(db, context, () => phase(db), cancellationToken);
    }

    /// <summary>
    /// Runs <paramref name="effect"/> in one transaction, so the status change and the Work Item roll-up (saved separately
    /// by the workflow) commit together (R30). The context's hook runs after a successful effect, before the commit; a
    /// throw from either rolls everything back. A failed or unconfirmed effect is rolled back without the hook.
    /// </summary>
    public static async Task<OperationResult> CommitAsync(DevCraftDbContext db, OperationContext context, Func<OperationResult> effect, CancellationToken cancellationToken)
    {
        // Who the change is for, for DevCraft Announce (WI-140 R5.2): a Manager directive or the operator.
        db.ChangeScope ??= new Core.Announce.ChangeScope(context.Author.Origin == Core.Workflow.LogAuthor.ManagerOrigin
            ? Core.Announce.AnnounceOrigin.Manager
            : Core.Announce.AnnounceOrigin.Operator);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var result = effect();
        if (!result.Result.Ok)
        {
            await transaction.RollbackAsync(cancellationToken);
            return result;
        }

        if (context.BeforeCommit is { } beforeCommit)
        {
            await beforeCommit(db, cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return result;
    }
}
