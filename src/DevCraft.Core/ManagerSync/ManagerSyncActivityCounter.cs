using DevCraft.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Core.ManagerSync;

/// <summary>
/// Counts what the heartbeat reports (R16): active work is the Features marked active, active agents are the agent runs
/// that have not ended. Read fresh each cycle.
/// </summary>
public sealed class ManagerSyncActivityCounter(IDbContextFactory<DevCraftDbContext> factory)
{
    public async Task<ManagerSyncActivity> CountAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        var work = await db.Features.CountAsync(f => f.IsActive, cancellationToken);
        var agents = await db.AgentRuns.CountAsync(r => r.EndedAt == null, cancellationToken);
        return new ManagerSyncActivity(work, agents);
    }
}
