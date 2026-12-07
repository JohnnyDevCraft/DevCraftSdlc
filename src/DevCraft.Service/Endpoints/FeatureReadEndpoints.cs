using DevCraft.Core.FeatureReads;

namespace DevCraft.Service.Endpoints;

/// <summary>
/// The bounded, lossless Feature reads agents use (WI-8): log index and summary, exact entry and chunk reads, bootstrap,
/// resources and the current-cycle handoff. Every response fits <see cref="ResponseBudget"/>; the legacy detail and
/// context routes in <see cref="FeatureEndpoints"/> are left as they were.
/// </summary>
public static class FeatureReadEndpoints
{
    public static void Map(WebApplication app)
    {
        var features = app.MapGroup(FeatureReadRoutes.Prefix);

        features.MapGet(FeatureReadRoutes.LogsTemplate, async (Guid id, HttpRequest request, FeatureReadService reads, CancellationToken cancellationToken) =>
        {
            var q = request.Query;
            if (!LogIndexRequest.TryParse(q["limit"], q["type"], q["status"], q["author"], q["origin"], q["after"], q["before"], q["order"], q["cursor"], out var query, out var error))
            {
                return ReadResults.Bad(error);
            }

            return ReadResults.From(await reads.ListLogsAsync(id, query, cancellationToken));
        });

        features.MapGet(FeatureReadRoutes.LogSummaryTemplate, async (Guid id, FeatureReadService reads, CancellationToken cancellationToken) =>
            ReadResults.From(await reads.SummaryAsync(id, cancellationToken)));

        features.MapGet(FeatureReadRoutes.LogEntryTemplate, async (Guid id, Guid logId, HttpRequest request, FeatureReadService reads, CancellationToken cancellationToken) =>
        {
            if (!ChunkRange.TryParse(request, out var offset, out var length, out var error))
            {
                return ReadResults.Bad(error);
            }

            return ReadResults.From(await reads.ReadLogEntryAsync(id, logId, offset, length, cancellationToken));
        });
    }
}
