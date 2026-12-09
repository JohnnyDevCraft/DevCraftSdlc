using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Data;
using DevCraft.Core.Retrieval;
using DevCraft.Service.Operations;
using DevCraft.Service.Operations.Retrieval;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Service.Endpoints;

/// <summary>
/// Bounded Feature retrieval for agents (WI-132): the manifest, collection pages, resources, the log index, single
/// entries, and resolving or reopening entries. Logic lives in
/// <c>Operations/Retrieval</c>; these handlers only bind the request.
/// </summary>
public static class RetrievalEndpoints
{
    public static void Map(WebApplication app)
    {
        var features = app.MapGroup("/api/features");

        // WI-132 R4.5: a run records what it read in full.
        app.MapPost("/api/runs/{runId:guid}/acknowledge", async (
            Guid runId, AcknowledgeRequest? body, IDbContextFactory<DevCraftDbContext> factory, CancellationToken cancellationToken) =>
        {
            await using var db = await factory.CreateDbContextAsync(cancellationToken);
            return await Acknowledgement.AcknowledgeAsync(db, runId, body, cancellationToken);
        });

        // WI-132 R1: the Feature Resource Manifest replaces the old all-in-one context (C1: no legacy shape).
        features.MapGet("/{id:guid}/context", async (Guid id, Guid? runId, IDbContextFactory<DevCraftDbContext> factory, CancellationToken cancellationToken) =>
        {
            await using var db = await factory.CreateDbContextAsync(cancellationToken);
            var (set, refusal) = await RunTracking.LoadAsync(db, id, runId, cancellationToken);
            if (set is null)
            {
                return refusal!;
            }

            var manifest = FeatureManifestBuilder.Build(set, new RetrievalUrls(id, runId));
            await RunTracking.ManifestRequestedAsync(db, set.Run, cancellationToken);
            return RetrievalResults.Ok(manifest);
        });

        features.MapGet("/{id:guid}/context/collections/{name}", async (
            Guid id, string name, string? cursor, Guid? runId, IDbContextFactory<DevCraftDbContext> factory, CancellationToken cancellationToken) =>
        {
            await using var db = await factory.CreateDbContextAsync(cancellationToken);
            var (set, refusal) = await RunTracking.LoadAsync(db, id, runId, cancellationToken);
            if (set is null)
            {
                return refusal!;
            }

            var urls = new RetrievalUrls(id, runId);
            var collections = FeatureManifestBuilder.Collections(set, urls);
            if (!collections.TryGetValue(name, out var items))
            {
                return RetrievalResults.NotFound($"No collection named {name}.");
            }

            var decoded = RetrievalCursor.Decode(cursor);
            if (decoded is null)
            {
                return RetrievalResults.Bad("The cursor is missing or not valid. Read the manifest again and follow its next URLs.");
            }

            var revision = FeatureManifestBuilder.Revision(set, collections);
            if (decoded.Owner != FeatureManifestBuilder.CursorOwner(id, name, runId) || decoded.Snapshot != revision || decoded.Position > items.Count)
            {
                return RetrievalResults.Stale(
                    "The manifest changed since this page link was issued, so this page could mix revisions. Read the manifest again and follow its new links.",
                    urls.Manifest);
            }

            return RetrievalResults.Ok(FeatureManifestBuilder.CollectionPage(name, items, (int)decoded.Position, revision, set, urls));
        });

        features.MapGet("/{id:guid}/resources/{resourceId}", async (
            Guid id, string resourceId, int? offset, string? revision, Guid? runId, IDbContextFactory<DevCraftDbContext> factory, CancellationToken cancellationToken) =>
        {
            await using var db = await factory.CreateDbContextAsync(cancellationToken);
            var (set, refusal) = await RunTracking.LoadAsync(db, id, runId, cancellationToken, requiredLogs: false);
            if (set is null)
            {
                return refusal!;
            }

            var resource = set.Find(resourceId);
            if (resource is null)
            {
                return RetrievalResults.NotFound("No such resource on this Feature, its Work Item, Project or linked library.");
            }

            var urls = new RetrievalUrls(id, runId);
            var (chunk, chunkRefusal) = ChunkResponder.Slice(resource.Id, resource.Type, resource.Name, resource.Text, null, offset ?? 0, revision,
                urls.Resource(resource.Id), (next, rev) => urls.ResourceChunk(resource.Id, next, rev));
            if (chunk is null)
            {
                return chunkRefusal!;
            }

            await RunTracking.RetrievedAsync(db, set.Run, chunk, cancellationToken);
            return RetrievalResults.Ok(chunk);
        });

        // WI-132 R3.8-R3.10: record or withdraw a resolution; the response is the entry's resolution state.
        features.MapPost("/{id:guid}/logs/{logId:guid}/resolve", async (
            Guid id, Guid logId, ResolveLogRequest? body, FeatureOperations operations, IDbContextFactory<DevCraftDbContext> factory, CancellationToken cancellationToken) =>
            await ResolutionState(await operations.ResolveLogAsync(id, logId, body?.Note, body?.RunId, OperationContext.Operator, cancellationToken), factory, logId, cancellationToken));

        features.MapPost("/{id:guid}/logs/{logId:guid}/reopen", async (
            Guid id, Guid logId, ReopenLogRequest? body, FeatureOperations operations, IDbContextFactory<DevCraftDbContext> factory, CancellationToken cancellationToken) =>
            await ResolutionState(await operations.ReopenLogAsync(id, logId, body?.RunId, OperationContext.Operator, cancellationToken), factory, logId, cancellationToken));

        features.MapGet("/{id:guid}/logs", async (
            Guid id, HttpRequest request, IDbContextFactory<DevCraftDbContext> factory, CancellationToken cancellationToken,
            string? order, int? iteration, string? type, string? status, string? author, string? contains,
            DateTime? from, DateTime? to, string? resolution, int? limit, string? cursor, Guid? runId) =>
        {
            await using var db = await factory.CreateDbContextAsync(cancellationToken);
            if (!await db.Features.AnyAsync(f => f.Id == id, cancellationToken))
            {
                return RetrievalResults.NotFound("Feature not found.");
            }

            var run = await RunTracking.ValidateAsync(db, id, runId, cancellationToken);
            if (run.Refusal is not null)
            {
                return run.Refusal;
            }

            var urls = new RetrievalUrls(id, runId);
            var filter = new FeatureLogQueries.IndexFilter(order, iteration, type, status, author, contains, from, to, resolution, limit, cursor);
            return await FeatureLogQueries.IndexAsync(db, urls, filter, next => NextPage(request, urls.LogIndex, next), cancellationToken);
        });

        features.MapGet("/{id:guid}/logs/{logId:guid}", async (
            Guid id, Guid logId, IDbContextFactory<DevCraftDbContext> factory, CancellationToken cancellationToken, int? offset, string? revision, Guid? runId) =>
        {
            await using var db = await factory.CreateDbContextAsync(cancellationToken);
            var run = await RunTracking.ValidateAsync(db, id, runId, cancellationToken);
            if (run.Refusal is not null)
            {
                return run.Refusal;
            }

            var (result, chunk) = await FeatureLogQueries.EntryAsync(db, new RetrievalUrls(id, runId), logId, offset ?? 0, revision, cancellationToken);
            if (chunk is not null)
            {
                await RunTracking.RetrievedAsync(db, run.Run, chunk, cancellationToken);
            }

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

    private static async Task<IResult> ResolutionState(OperationResult result, IDbContextFactory<DevCraftDbContext> factory, Guid logId, CancellationToken cancellationToken)
    {
        if (!result.Result.Ok)
        {
            return ApiResults.From(result);
        }

        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        var log = await db.FeatureLogs.AsNoTracking().Where(l => l.Id == logId)
            .Select(l => new LogResolutionState(l.Id, l.ResolvedAt != null, l.ResolvedAt, l.ResolvedBy, l.ResolvedByRunId, l.ResolutionNote))
            .SingleAsync(cancellationToken);
        return RetrievalResults.Ok(log);
    }
}
