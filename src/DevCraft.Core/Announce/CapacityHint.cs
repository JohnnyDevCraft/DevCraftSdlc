using DevCraft.Core.Data;

namespace DevCraft.Core.Announce;

/// <summary>
/// Whether every agent slot is taken when the utterance is composed (WI-140 R6.3, Analysis A17). The run that just
/// reported is still open while its agent prints its last words, so the Features in the utterance do not count their
/// own reported runs.
/// </summary>
public static class CapacityHint
{
    public static bool SlotsFull(DevCraftDbContext db, IReadOnlyCollection<Guid> featureIds, int maxConcurrentAgents) =>
        db.AgentRuns.Count(r => r.EndedAt == null && !(r.Reported && r.FeatureId != null && featureIds.Contains(r.FeatureId.Value)))
        >= Math.Max(1, maxConcurrentAgents);
}
