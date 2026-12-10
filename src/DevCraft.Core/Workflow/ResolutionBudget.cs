using DevCraft.Core.Domain;

namespace DevCraft.Core.Workflow;

/// <summary>
/// The automatic block resolution budget of a Feature (WI-133 R5.1 to R5.5). Each resolver the loop starts counts one
/// attempt; the count resets only on an operator Run or Unblock and on the four stage transitions, never on Block, an
/// agent Unblock or a comment (PD4, PD10, C6). Counting per original stage needs no stage column: any stage transition
/// resets it.
/// </summary>
public static class ResolutionBudget
{
    public static int Attempts(Feature feature) => feature.ResolutionAttempts ?? 0;

    /// <summary>True when no further resolver may start automatically (a limit of 0 never allows one, PD6).</summary>
    public static bool Exhausted(Feature feature, int limit) => Exhausted(Attempts(feature), limit);

    /// <summary>True when <paramref name="attempts"/> leave no automatic start under <paramref name="limit"/>.</summary>
    public static bool Exhausted(int attempts, int limit) => attempts >= limit;

    /// <summary>Counts one attempt; saved with the resolver run it belongs to.</summary>
    public static int Count(Feature feature) => (feature.ResolutionAttempts = Attempts(feature) + 1).Value;

    /// <summary>True when the "automatic resolution stopped" entry was not yet written for <paramref name="block"/>.</summary>
    public static bool NeedsEscalation(Feature feature, FeatureLog block) =>
        feature.ResolutionEscalatedAt is not { } at || (block.LogDate is { } blockedAt && at < blockedAt);

    public static void MarkEscalated(Feature feature, FeatureLog block, DateTime now) =>
        feature.ResolutionEscalatedAt = block.LogDate is { } blockedAt && blockedAt > now ? blockedAt : now;

    public static void Reset(Feature feature)
    {
        feature.ResolutionAttempts = null;
        feature.ResolutionEscalatedAt = null;
    }

    public static string Escalation(int limit) =>
        $"Automatic resolution stopped after {limit} attempt{(limit == 1 ? "" : "s")}. Answer in the Feature log, then Unblock, or press Run to allow another attempt.";
}
