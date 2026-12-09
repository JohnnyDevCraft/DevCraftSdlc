using System.Text;
using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using DevCraft.Core.Retrieval;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Core.Automation;

/// <summary>
/// Compares what a run must read with what it acknowledged (WI-132 R4.8-R4.10, TASK-163). The required set is the one the
/// latest manifest shows for that run. Acknowledgements carry over from earlier runs of the same Feature, kind, step,
/// iteration, agent and review agent (null equal to null) while the resource's revision is unchanged: a retry or restart
/// of the same step by the same agent, never another review agent of the same iteration (R4.10).
/// </summary>
public sealed class CompletionValidator(DevCraftDbContext db)
{
    /// <summary>Text every R4.9 warning starts with, so it can be recognized.</summary>
    public const string WarningMarker = "Completed without validated reading:";

    private const int Listed = 20;

    /// <summary>The required resources <paramref name="run"/> (and its carried-over runs) has not acknowledged.</summary>
    public IReadOnlyList<FeatureResourceSet.RequiredItem> Missing(AgentRun run)
    {
        var set = FeatureResourceSet.Load(db, run.FeatureId!.Value, run);
        if (set is null)
        {
            return [];
        }

        var runs = CarryOverRuns(run);
        var acknowledged = db.RunResources.AsNoTracking()
            .Where(r => runs.Contains(r.RunId) && r.AcknowledgedAt != null)
            .Select(r => new { r.ResourceId, r.Revision })
            .AsEnumerable()
            .Select(r => (r.ResourceId, r.Revision))
            .ToHashSet();
        return set.Required().Where(r => !acknowledged.Contains((r.Id, r.Revision))).ToList();
    }

    /// <summary>This run and the earlier runs of the same agent whose acknowledgements and retrievals it inherits (R4.10).</summary>
    public List<Guid> CarryOverRuns(AgentRun run) =>
        db.AgentRuns.AsNoTracking()
            .Where(r => r.FeatureId == run.FeatureId && r.Kind == run.Kind && r.Status == run.Status
                        && (r.Iteration == run.Iteration || (r.Iteration == null && run.Iteration == null))
                        && (r.AgentId == run.AgentId || (r.AgentId == null && run.AgentId == null))
                        && (r.ReviewAgentId == run.ReviewAgentId || (r.ReviewAgentId == null && run.ReviewAgentId == null))
                        && (r.Id == run.Id || r.StartedAt <= run.StartedAt))
            .Select(r => r.Id)
            .ToList();

    /// <summary>The structured refusal (R4.8, D5): at most 20 missing IDs and revisions plus the total, under 5,000 characters.</summary>
    public static string Refusal(IReadOnlyList<FeatureResourceSet.RequiredItem> missing)
    {
        var text = new StringBuilder();
        text.Append($"Completion refused: {missing.Count} required resource(s) of the latest Feature manifest are not acknowledged. ");
        text.Append("Read the manifest again, retrieve each one in full by its url, acknowledge it (POST /api/runs/{runId}/acknowledge with its id and revision), then complete; ");
        text.Append("if you cannot obtain one, block with the reason instead.\nMissing:\n");
        AppendList(text, missing);
        return Fit(text);
    }

    /// <summary>The R4.9 warning for a run that completed without validation, or after a review's one refusal (D2).</summary>
    public static string Warning(AgentRun run, IReadOnlyList<FeatureResourceSet.RequiredItem> missing, bool validated)
    {
        var text = new StringBuilder();
        text.Append($"{WarningMarker} {run.Kind} run {run.Id} ");
        text.Append(validated
            ? $"completed with {missing.Count} required resource(s) not acknowledged after its completion was refused once."
            : $"did not read the Feature manifest with its run ID, so DevCraft could not check what it read. {missing.Count} required resource(s) were not acknowledged.");
        if (missing.Count > 0)
        {
            text.Append("\nUnacknowledged:\n");
            AppendList(text, missing);
        }

        return Fit(text);
    }

    private static void AppendList(StringBuilder text, IReadOnlyList<FeatureResourceSet.RequiredItem> missing)
    {
        foreach (var item in missing.Take(Listed))
        {
            var name = item.Name.Length > 80 ? item.Name[..77] + "..." : item.Name;
            text.Append($"- {item.Id} revision {item.Revision} ({name})\n");
        }

        if (missing.Count > Listed)
        {
            text.Append($"- and {missing.Count - Listed} more\n");
        }
    }

    private static string Fit(StringBuilder text)
    {
        var value = text.ToString().TrimEnd();
        return value.Length < ResponseBudget.MaxNoticeChars ? value : value[..(ResponseBudget.MaxNoticeChars - 4)] + " ...";
    }
}
