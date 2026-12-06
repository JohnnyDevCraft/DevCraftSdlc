using DevCraft.Core.Data;
using DevCraft.Core.Domain.ManagerSync;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Core.ManagerSync.Connection;

/// <summary>Reads and changes the single <see cref="ManagerSyncState"/> row, one change at a time.</summary>
public sealed class ManagerSyncStateStore(IDbContextFactory<DevCraftDbContext> factory, IClock clock)
{
    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>The stored state, or a new unsaved one when none exists yet.</summary>
    public async Task<ManagerSyncState> GetAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        return await db.ManagerSyncStates.AsNoTracking().SingleOrDefaultAsync(s => s.Id == ManagerSyncState.SingletonId, cancellationToken)
               ?? new ManagerSyncState();
    }

    /// <summary>Applies <paramref name="change"/> to the row (created when missing) and saves it.</summary>
    public async Task UpdateAsync(Action<ManagerSyncState> change, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            await using var db = await factory.CreateDbContextAsync(cancellationToken);
            var state = await db.ManagerSyncStates.SingleOrDefaultAsync(s => s.Id == ManagerSyncState.SingletonId, cancellationToken);
            if (state is null)
            {
                state = new ManagerSyncState();
                db.ManagerSyncStates.Add(state);
            }

            change(state);
            state.UpdatedAt = clock.UtcNow;
            await db.SaveChangesAsync(cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }
}
