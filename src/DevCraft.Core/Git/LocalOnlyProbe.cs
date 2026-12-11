using DevCraft.Core.Automation;
using DevCraft.Core.Domain;

namespace DevCraft.Core.Git;

/// <summary>
/// Whether a Feature takes the local-only path, for the clients' labels (WI-143 R8.4, R9.1): it has no pull request, and
/// either it was merged locally or its copy exists and has no remote. Read live, never stored (R6.2); a copy Git cannot
/// read counts as not local-only, so the label never claims more than DevCraft knows.
/// </summary>
public static class LocalOnlyProbe
{
    public static bool IsLocalOnly(Feature feature, ILocalGit git)
    {
        if (feature.PullRequestUrl is not null)
        {
            return false;
        }

        if (feature.LocalMergeStatus is LocalMergeStatus.Merged or LocalMergeStatus.MergedManually)
        {
            return true;
        }

        if (feature.Repo is null)
        {
            return false;
        }

        var path = WorkingCopyAllocator.PathOf(feature.Repo);
        return Path.IsPathRooted(path) && Directory.Exists(path) && git.Remotes(path) is { Ok: true, LocalOnly: true };
    }
}
