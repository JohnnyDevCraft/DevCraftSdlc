using DevCraft.Core.Data;

namespace DevCraft.Core.Announce;

/// <summary>
/// Whether every agent slot is taken when the utterance is composed (WI-140 R6.3, Analysis A17). The run that just
/// reported is still open while its agent prints its last words, so the Features in the utterance do not count their
/// own reported runs. Nor do they count runs started after <c>asOf</c>, the commit: the scheduler started those for the
/// change being announced (PR #15 review B1). Other Features' runs always count.
/// </summary>
public static class CapacityHint
{
    public static bool SlotsFull(DevCraftDbContext db, IReadOnlyCollection<Guid> featureIds, int maxConcurrentAgents, DateTime? asOf = null)
    {
        var after = asOf ?? DateTime.MaxValue;
        return db.AgentRuns.Count(r => r.EndedAt == null
                                       && !(r.FeatureId != null && featureIds.Contains(r.FeatureId.Value) && (r.Reported || r.StartedAt > after)))
               >= Math.Max(1, maxConcurrentAgents);
    }
}
