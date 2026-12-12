using DevCraft.Core.Automation;
using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using DevCraft.Core.Git;

namespace DevCraft.Core.Workflow.AutoMerge;

/// <summary>
/// The evidence of a local-only Feature (WI-145 R32 to R37): the Build &amp; Test run DevCraft decided on, for exactly this
/// branch tip and base tip. Reads the database and local Git only.
/// </summary>
public sealed class LocalEvidence(DevCraftDbContext db, AutomationOptions options, ILocalGit git)
{
    public MergeEvidence Of(Feature feature, LocalReview local)
    {
        var path = WorkingCopyAllocator.PathOf(feature.Repo!);
        if (git.Tip(path, local.BaseBranch) is not { } baseTip)
        {
            return Missing(local, AutoMergeReasons.LocalMergeUnknown($"The tip of {local.BaseBranch} could not be read in {path}"));
        }

        if (git.IsAncestor(path, local.Tip, local.BaseBranch))
        {
            return Missing(local, AutoMergeReasons.AlreadyOnBase(local.BaseBranch));
        }

        if (ValidationRuns.At(db, feature, local.Tip, baseTip) is { } validation)
        {
            return validation.Payload.Passed switch
            {
                true => new MergeEvidence(local.Tip, true, []),
                false => Missing(local, AutoMergeReasons.ValidationFailed(validation.Payload.Reason)),
                null => Missing(local, AutoMergeReasons.ValidationRunning),
            };
        }

        if (git.MergePreview(path, baseTip, local.Tip) is { Clean: false } preview)
        {
            return Missing(local, preview.Error is null
                ? AutoMergeReasons.LocalConflict(local.BaseBranch, preview.ConflictPaths)
                : AutoMergeReasons.LocalMergeUnknown(preview.Error));
        }

        return Missing(local, AgentSelector.BuildTest(db, feature.ProjectId, options.BuiltInAgents) is null
            ? AutoMergeReasons.NoBuildTestAgent
            : AutoMergeReasons.ValidationWaits);
    }

    private static MergeEvidence Missing(LocalReview local, AutoMergeReason reason) => new(local.Tip, false, [reason]);
}
