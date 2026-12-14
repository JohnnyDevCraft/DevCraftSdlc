using DevCraft.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Core.ManagerSync;

/// <summary>
/// Sends acknowledged records again (WI-151 TASK-055, R11): each selected live, not excluded, acknowledged record gets the
/// next revision under the scan gate, so the normal push sends it. Used when Manager has lost rows it once acknowledged.
/// No epoch change and no ID change.
/// </summary>
public sealed class ManagerResend(IDbContextFactory<DevCraftDbContext> factory, ManagerChangeScanner scanner)
{
    /// <summary>Returns how many records will be sent again.</summary>
    public async Task<int> ResendAsync(ManagerResendRequest request, CancellationToken cancellationToken = default)
    {
        if (request.Records is not { Count: > 0 } && request.ProjectId is null && request.EntityType is null)
        {
            throw new ArgumentException("Choose records, a Project or an entity type to resend.", nameof(request));
        }

        var selected = new HashSet<ManagerSyncRef>(request.Records ?? []);
        if (request.ProjectId is { } projectId)
        {
            await using var db = await factory.CreateDbContextAsync(cancellationToken);
            selected.UnionWith(await ManagerSyncProjectScope.RefsAsync(db, projectId, cancellationToken));
        }

        return await scanner.ResendAsync(
            row => row.EntityType == request.EntityType || selected.Contains(new ManagerSyncRef(row.EntityType, row.SourceId)),
            cancellationToken);
    }
}
