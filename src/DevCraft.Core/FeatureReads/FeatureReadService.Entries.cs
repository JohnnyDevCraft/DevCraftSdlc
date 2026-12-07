using Microsoft.EntityFrameworkCore;

namespace DevCraft.Core.FeatureReads;

public sealed partial class FeatureReadService
{
    private const string LogNotFound = "Log entry not found.";

    /// <summary>
    /// One entry of this Feature, loaded alone (WI-8 TASK-301). An ID of another Feature's entry gives the same 404 as an
    /// unknown one. Without an offset the whole entry comes back when it fits, otherwise the first chunk.
    /// </summary>
    public async Task<ReadResult<LogEntryRead>> ReadLogEntryAsync(Guid featureId, Guid logId, int? offset, int? length, CancellationToken cancellationToken = default)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        var row = await db.FeatureLogs.AsNoTracking()
            .Where(l => l.Id == logId && l.FeatureId == featureId)
            .Select(LogIndexQuery.Row)
            .FirstOrDefaultAsync(cancellationToken);
        if (row is null)
        {
            return ReadResult<LogEntryRead>.NotFound(LogNotFound);
        }

        var served = Served(row);
        var remote = IsRemote(row.Origin);
        var author = AuthorName(row);
        if (!BudgetedChunk.TryRead(served, offset ?? 0, length, chunk => new LogEntryRead(
                row.Id, row.LogDate, row.Type, row.Status, author, row.AgentId, row.ReviewAgentId, row.AgentProcessId, row.Origin, remote,
                chunk.Offset, chunk.Length, chunk.TotalLength, chunk.NextOffset, chunk.HasMore, chunk.Content), out var entry, out var error))
        {
            return ReadResult<LogEntryRead>.Invalid(error);
        }

        return ReadResult<LogEntryRead>.Ok(entry);
    }
}
