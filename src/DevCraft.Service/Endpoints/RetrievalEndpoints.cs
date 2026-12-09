using DevCraft.Core.Data;
using DevCraft.Service.Operations.Retrieval;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Service.Endpoints;

/// <summary>
/// Bounded Feature retrieval for agents (WI-132): the log index and single entries. Logic lives in
/// <c>Operations/Retrieval</c>; these handlers only bind the request.
/// </summary>
public static class RetrievalEndpoints
{
    public static void Map(WebApplication app)
    {
        var features = app.MapGroup("/api/features");

        features.MapGet("/{id:guid}/logs", async (
            Guid id, HttpRequest request, IDbContextFactory<DevCraftDbContext> factory, CancellationToken cancellationToken,
            string? order, int? iteration, string? type, string? status, string? author, string? contains,
            DateTime? from, DateTime? to, string? resolution, int? limit, string? cursor) =>
        {
            await using var db = await factory.CreateDbContextAsync(cancellationToken);
            if (!await db.Features.AnyAsync(f => f.Id == id, cancellationToken))
            {
                return RetrievalResults.NotFound("Feature not found.");
            }

            var urls = new RetrievalUrls(id, null);
            var filter = new FeatureLogQueries.IndexFilter(order, iteration, type, status, author, contains, from, to, resolution, limit, cursor);
            return await FeatureLogQueries.IndexAsync(db, urls, filter, next => NextPage(request, urls.LogIndex, next), cancellationToken);
        });

        features.MapGet("/{id:guid}/logs/{logId:guid}", async (
            Guid id, Guid logId, IDbContextFactory<DevCraftDbContext> factory, CancellationToken cancellationToken, int? offset, string? revision) =>
        {
            await using var db = await factory.CreateDbContextAsync(cancellationToken);
            var (result, _) = await FeatureLogQueries.EntryAsync(db, new RetrievalUrls(id, null), logId, offset ?? 0, revision, cancellationToken);
            return result;
        });
    }

    /// <summary>The same request with the cursor replaced, so every filter carries over to the next page.</summary>
    private static string NextPage(HttpRequest request, string path, string cursor)
    {
        var query = request.Query.Where(q => !string.Equals(q.Key, "cursor", StringComparison.OrdinalIgnoreCase))
            .SelectMany(q => q.Value.Select(v => $"{Uri.EscapeDataString(q.Key)}={Uri.EscapeDataString(v ?? "")}"))
            .Append($"cursor={cursor}");
        return $"{path}?{string.Join("&", query)}";
    }
}
