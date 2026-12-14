using DevCraft.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Core.ManagerSync;

/// <summary>
/// The operator's retry of held records (WI-151 TASK-054, R10): one record, a Project and its descendants, or everything.
/// The holds are cleared under the scan gate with their attempts and backoff; excluded records are never touched. The
/// next push sends the released records in dependency order, parents first.
/// </summary>
public sealed class ManagerHoldRetry(IDbContextFactory<DevCraftDbContext> factory, ManagerChangeScanner scanner)
{
    /// <summary>Returns how many holds were cleared.</summary>
    public async Task<int> RetryAsync(ManagerHoldRetryRequest request, CancellationToken cancellationToken = default)
    {
        IReadOnlySet<ManagerSyncRef>? selected = request.Scope switch
        {
            ManagerHoldRetryScope.All => null,
            ManagerHoldRetryScope.Record when request.Record is { } record => new HashSet<ManagerSyncRef> { record },
            ManagerHoldRetryScope.Project when request.ProjectId is { } projectId => await ProjectAsync(projectId, cancellationToken),
            _ => throw new ArgumentException("A record retry needs the record, and a Project retry needs the Project.", nameof(request)),
        };
        return await scanner.ReleaseHeldAsync(selected, cancellationToken);
    }

    private async Task<HashSet<ManagerSyncRef>> ProjectAsync(Guid projectId, CancellationToken cancellationToken)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        return await ManagerSyncProjectScope.RefsAsync(db, projectId, cancellationToken);
    }
}
