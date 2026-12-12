using DevCraft.Core.Domain;
using DevCraft.Core.Git;

namespace DevCraft.Core.Automation;

/// <summary>
/// The local review target of a Feature with no pull request (WI-143 R8.1): its copy has no remote, its branch exists and
/// the base resolves. Read live from the copy; the loop and the automatic merge decision share it.
/// </summary>
public sealed class LocalReviewReader(AutomationOptions options, IGitInspector git, ILocalGit local)
{
    /// <summary>Null when the Feature is not local-only, and when Git cannot be read; nothing is blocked from here.</summary>
    public LocalReview? Of(Feature feature)
    {
        if (feature.Repo is null || !BranchNames.IsSafe(feature.Branch))
        {
            return null;
        }

        var path = WorkingCopyAllocator.PathOf(feature.Repo);
        if (!git.Exists(path) || local.Remotes(path) is not { Ok: true, LocalOnly: true })
        {
            return null;
        }

        var resolved = local.ResolveLocalBase(path, options.BaseBranch);
        if (resolved.Branch is null || local.Tip(path, feature.Branch!) is not { } tip)
        {
            return null;
        }

        return new LocalReview(resolved.Branch, feature.Branch!, local.MergeBase(path, resolved.Branch, feature.Branch!), tip);
    }
}
