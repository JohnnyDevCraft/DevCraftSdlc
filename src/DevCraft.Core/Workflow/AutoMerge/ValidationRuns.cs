using DevCraft.Core.Data;
using DevCraft.Core.Domain;

namespace DevCraft.Core.Workflow.AutoMerge;

/// <summary>Finds a Feature's Build &amp; Test runs (WI-145 R34, R35). Only runs since the last move to Approval count.</summary>
public static class ValidationRuns
{
    /// <summary>The latest run, whatever it validated.</summary>
    public static (AgentRun Run, ValidationPayload Payload)? Latest(DevCraftDbContext db, Feature feature) => Of(db, feature).FirstOrDefault();

    /// <summary>The run that counts for this head and base: the latest one the operator did not ask to repeat.</summary>
    public static (AgentRun Run, ValidationPayload Payload)? At(DevCraftDbContext db, Feature feature, string head, string baseCommit) =>
        Of(db, feature).FirstOrDefault(r => r!.Value.Payload.Head == head && r.Value.Payload.BaseCommit == baseCommit && !r.Value.Payload.Retried);

    /// <summary>The latest run, when DevCraft decided that it failed and the operator did not ask to repeat it.</summary>
    public static (AgentRun Run, ValidationPayload Payload)? Failed(DevCraftDbContext db, Feature feature) =>
        Latest(db, feature) is { Payload: { Passed: false, Retried: false } } failed ? failed : null;

    private static IEnumerable<(AgentRun Run, ValidationPayload Payload)?> Of(DevCraftDbContext db, Feature feature) => db.AgentRuns
        .Where(r => r.FeatureId == feature.Id && r.Kind == AgentRunKind.BuildTest && (feature.Status != FeatureStatus.Approval || r.StartedAt >= feature.StatusChangedAt))
        .OrderByDescending(r => r.StartedAt)
        .AsEnumerable()
        .Select(r => (Run: r, Payload: ValidationPayload.Of(r)))
        .Where(r => r.Payload is not null)
        .Select(r => ((AgentRun, ValidationPayload)?)(r.Run, r.Payload!));
}
