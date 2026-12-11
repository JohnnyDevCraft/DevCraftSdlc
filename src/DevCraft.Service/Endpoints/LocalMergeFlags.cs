using DevCraft.Core;
using DevCraft.Core.Automation;
using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using DevCraft.Core.Git;

namespace DevCraft.Service.Endpoints;

/// <summary>
/// The local-only label and the Merge Locally flag on a card or a Work Item row (WI-143 R8.4, R10.10): read live from the
/// copy, by the same rule for both, so the UI and the CLI offer Merge Locally exactly when the service would accept it.
/// </summary>
internal static class LocalMergeFlags
{
    public static (bool LocalOnly, LocalMergeEligibility? Eligibility) Read(Feature feature, ILocalGit localGit, DevCraftDbContext db, AutomationOptions options)
    {
        // Labels read through the short display cache; Merge Locally itself re-reads everything (PR #16 review S3).
        var localOnly = LocalOnlyProbe.IsLocalOnly(feature, localGit, RemoteDisplayCache.Shared);
        var eligibility = localOnly && feature.Status == FeatureStatus.Approval
            ? new LocalMerge(db, localGit, SystemClock.Instance, options.BaseBranch).Eligibility(feature)
            : null;
        return (localOnly, eligibility);
    }
}
