using DevCraft.Core.Domain;

namespace DevCraft.Core.Workflow;

/// <summary>
/// The evaluator's answer for one Feature or stage (WI-140 R4.1). <see cref="Stage"/> is the stage the action is about;
/// <see cref="NeedsEscalation"/> tells the engine to write the resolver escalation, which the evaluator never does (R4.3).
/// </summary>
public sealed record NextActionResult(
    NextActionKind Kind,
    FeatureStatus? Stage,
    string? AgentName = null,
    Guid? AgentId = null,
    bool Gated = false,
    IReadOnlyList<string>? ReviewAgents = null,
    bool NeedsEscalation = false,
    bool BlockedByPullRequest = false,
    FeatureStatus? ClosedStatus = null,
    string Reason = "")
{
    /// <summary>True when the loop would add the Feature as a run candidate.</summary>
    public bool StartsRun => Kind is NextActionKind.WillStart or NextActionKind.ResolverMayStart;
}
