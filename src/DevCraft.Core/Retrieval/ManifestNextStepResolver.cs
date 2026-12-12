using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using DevCraft.Core.Workflow;

namespace DevCraft.Core.Retrieval;

/// <summary>
/// Resolves the manifest's next step from the shared evaluator (WI-140 R3.2, R3.3, Analysis A18): an agent stage names
/// the next stage and its agent; Implementation waits for the pull request; Approval for review; Blocked names the stage
/// it returns to on unblock; a closed Feature has none.
/// </summary>
public static class ManifestNextStepResolver
{
    public static ManifestNextStep Resolve(DevCraftDbContext db, Feature feature)
    {
        var automation = feature.WorkItem.AutomationLevel;
        switch (feature.Status)
        {
            case FeatureStatus.Implementation:
                return Fixed(ManifestNextStepDisposition.AwaitingPullRequest);
            case FeatureStatus.Approval:
                // What the Feature waits for, in the merge evaluator's words (WI-145 R6); a local-only one has no pull request.
                return Fixed(ManifestNextStepDisposition.AwaitingApproval) with
                {
                    Note = $"{NextActionEvaluator.ForFeature(db, feature, resolutionLimit: 0).Reason} {ManifestNextStep.InformationalNote}",
                };
            case FeatureStatus.Blocked:
                var block = new FeatureWorkflow(db, SystemClock.Instance).LatestBlock(feature.Id);
                return block is null ? Fixed(ManifestNextStepDisposition.Unknown) : ForStage(db, feature.ProjectId, automation, block.Status);
            default:
                return FeatureLifecycle.NextAfter(feature.Status) is { } next
                    ? ForStage(db, feature.ProjectId, automation, next)
                    : Fixed(ManifestNextStepDisposition.Unknown);
        }
    }

    private static ManifestNextStep ForStage(DevCraftDbContext db, Guid projectId, AutomationLevel automation, FeatureStatus stage)
    {
        var result = NextActionEvaluator.ForStage(db, projectId, automation, stage);
        var disposition = result.Kind switch
        {
            NextActionKind.WillStart => ManifestNextStepDisposition.AutoContinue,
            NextActionKind.AwaitingRun => ManifestNextStepDisposition.AwaitingRun,
            NextActionKind.NoAgent => ManifestNextStepDisposition.NoAgent,
            _ => ManifestNextStepDisposition.Unknown,
        };
        return new ManifestNextStep(stage, result.AgentName, result.AgentId, result.Gated, result.AgentId is not null, disposition, ManifestNextStep.InformationalNote);
    }

    private static ManifestNextStep Fixed(ManifestNextStepDisposition disposition) =>
        new(null, null, null, false, false, disposition, ManifestNextStep.InformationalNote);
}
