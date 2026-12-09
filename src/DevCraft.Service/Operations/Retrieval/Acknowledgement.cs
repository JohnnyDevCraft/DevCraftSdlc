using DevCraft.Core;
using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Automation;
using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using DevCraft.Core.Retrieval;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Service.Operations.Retrieval;

/// <summary>
/// Records that a run read resources (WI-132 TASK-162, R4.5, A10). An item must belong to the run's Feature and have a
/// recorded full retrieval of that revision, by this run or a run it carries over from (R4.10). Repeating an item changes
/// nothing. Retrieved, acknowledged and resolved stay separate states.
/// </summary>
public static class Acknowledgement
{
    public const int MaxItems = 200;

    public static async Task<IResult> AcknowledgeAsync(DevCraftDbContext db, Guid runId, AcknowledgeRequest? request, CancellationToken cancellationToken)
    {
        var items = request?.Items ?? [];
        if (items.Count == 0 || items.Count > MaxItems)
        {
            return RetrievalResults.Bad($"Send between 1 and {MaxItems} items, each with resourceId and revision.");
        }

        var run = await db.AgentRuns.AsNoTracking().FirstOrDefaultAsync(r => r.Id == runId, cancellationToken);
        if (run?.FeatureId is not { } featureId)
        {
            return RetrievalResults.NotFound("No Feature run with that ID.");
        }

        if (!FeatureResourceSet.RunIsOpen(run))
        {
            return RetrievalResults.Conflict("run_closed", "This run has ended or already reported; nothing was recorded for it.");
        }

        var set = FeatureResourceSet.Load(db, featureId, run, requiredLogs: false)!; // lookup only: logs are checked by ID below (R2.10)
        var urls = new RetrievalUrls(featureId, runId);
        var runs = new CompletionValidator(db).CarryOverRuns(run);
        var ids = items.Select(i => i?.ResourceId).OfType<string>().Distinct().ToList();
        var logIds = ids.Select(i => Guid.TryParse(i, out var g) ? g : Guid.Empty).Where(g => g != Guid.Empty).ToList();
        var featureLogs = (await db.FeatureLogs.Where(l => l.FeatureId == featureId && logIds.Contains(l.Id)).Select(l => l.Id).ToListAsync(cancellationToken)).ToHashSet();
        var retrievals = await db.RunResources.Where(r => runs.Contains(r.RunId) && ids.Contains(r.ResourceId)).ToListAsync(cancellationToken);
        var now = RunTracking.Clock.UtcNow;
        List<AcknowledgeItem> accepted = [];
        List<AcknowledgeRejection> rejected = [];
        foreach (var item in items.Where(i => string.IsNullOrWhiteSpace(i?.ResourceId) || string.IsNullOrWhiteSpace(i.Revision)))
        {
            rejected.Add(new AcknowledgeRejection(item?.ResourceId, item?.Revision, "bad_request", "Each item needs both resourceId and revision.", null));
        }

        foreach (var item in items.Where(i => !string.IsNullOrWhiteSpace(i?.ResourceId) && !string.IsNullOrWhiteSpace(i.Revision)).DistinctBy(i => (i.ResourceId, i.Revision)))
        {
            var isLog = Guid.TryParse(item.ResourceId, out var logId) && featureLogs.Contains(logId);
            if (!isLog && set.Find(item.ResourceId) is null)
            {
                rejected.Add(new AcknowledgeRejection(item.ResourceId, item.Revision, "not_in_feature", "This resource does not belong to the run's Feature.", null));
                continue;
            }

            var matching = retrievals.Where(r => r.ResourceId == item.ResourceId && r.Revision == item.Revision && r.RetrievedAt != null).ToList();
            if (matching.Count == 0)
            {
                var url = isLog ? urls.Log(logId) : urls.Resource(item.ResourceId);
                rejected.Add(new AcknowledgeRejection(item.ResourceId, item.Revision, "retrieve_first",
                    "No full retrieval of this revision is recorded for this run. Retrieve it to the last chunk, then acknowledge the revision you read.", url));
                continue;
            }

            var own = matching.FirstOrDefault(r => r.RunId == runId);
            if (own is null)
            {
                db.RunResources.Add(new RunResource { RunId = runId, ResourceId = item.ResourceId, Revision = item.Revision, RetrievedAt = matching.Min(r => r.RetrievedAt), AcknowledgedAt = now });
            }
            else
            {
                own.AcknowledgedAt ??= now;
            }

            accepted.Add(item);
        }

        await db.SaveChangesAsync(cancellationToken);
        var response = new AcknowledgeResponse(accepted, rejected);
        return rejected.Count == 0
            ? RetrievalResults.Ok(response)
            : Results.Json(response, RetrievalJson.Options, statusCode: StatusCodes.Status409Conflict);
    }
}
