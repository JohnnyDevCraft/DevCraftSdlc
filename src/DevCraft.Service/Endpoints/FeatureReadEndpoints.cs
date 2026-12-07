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

        features.MapGet(FeatureReadRoutes.BootstrapTemplate, async (Guid id, HttpRequest request, FeatureReadService reads, CancellationToken cancellationToken) =>
        {
            if (!TryRunId(request, out var runId, out var error))
            {
                return ReadResults.Bad(error);
            }

            var manifestOffset = 0;
            if (request.Query["manifestOffset"] is { Count: > 0 } text && !int.TryParse(text, out manifestOffset))
            {
                return ReadResults.Bad("manifestOffset must be a whole number.");
            }

            return ReadResults.From(await reads.BootstrapAsync(id, runId, manifestOffset, cancellationToken));
        });

        features.MapGet(FeatureReadRoutes.ResourceTemplate, async (Guid id, string kind, string resourceId, HttpRequest request, FeatureReadService reads, CancellationToken cancellationToken) =>
        {
            if (!TryRunId(request, out var runId, out var error) || !ChunkRange.TryParse(request, out var offset, out var length, out error))
            {
                return ReadResults.Bad(error);
            }

            return ReadResults.From(await reads.ReadResourceAsync(id, kind, resourceId, runId, offset, length, cancellationToken));
        });

        features.MapGet(FeatureReadRoutes.HandoffTemplate, async (Guid id, HttpRequest request, FeatureReadService reads, CancellationToken cancellationToken) =>
        {
            if (!TryRunId(request, out var runId, out var error))
            {
                return ReadResults.Bad(error);
            }

            var cursor = request.Query["cursor"].ToString();
            return ReadResults.From(await reads.HandoffAsync(id, runId, string.IsNullOrEmpty(cursor) ? null : cursor, cancellationToken));
        });
    }

    /// <summary>The optional <c>runId</c> query value.</summary>
    private static bool TryRunId(HttpRequest request, out Guid? runId, out string error)
    {
        runId = null;
        error = "";
        var text = request.Query["runId"].ToString();
        if (string.IsNullOrEmpty(text))
        {
            return true;
        }

        if (!Guid.TryParse(text, out var id))
        {
            error = "runId must be a run ID.";
            return false;
        }

        runId = id;
        return true;
    }
}
