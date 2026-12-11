using DevCraft.Core.Automation;
using DevCraft.Core.Domain;

namespace DevCraft.Core.Git;

/// <summary>
/// Whether a Feature takes the local-only path, for the clients' labels (WI-143 R8.4, R9.1): it has no pull request, and
/// either it was merged locally or its copy exists and has no remote. Read live, never stored (R6.2); a copy Git cannot
/// read counts as not local-only, so the label never claims more than DevCraft knows. Display callers pass
/// <see cref="RemoteDisplayCache"/>, and a closed Feature is never probed (PR #16 review S3); decisions pass none.
/// </summary>
public static class LocalOnlyProbe
{
    public static bool IsLocalOnly(Feature feature, ILocalGit git, RemoteDisplayCache? display = null)
    {
        if (feature.PullRequestUrl is not null)
        {
            return false;
        }

        if (feature.LocalMergeStatus is LocalMergeStatus.Merged or LocalMergeStatus.MergedManually)
        {
            return true;
        }

        if (feature.Repo is null || feature.Status is FeatureStatus.Complete or FeatureStatus.Canceled)
        {
            return false;
        }

        var path = WorkingCopyAllocator.PathOf(feature.Repo);
        if (!Path.IsPathRooted(path) || !Directory.Exists(path))
        {
            return false;
        }

        var remotes = display is null ? git.Remotes(path) : display.Read(git, path);
        return remotes is { Ok: true, LocalOnly: true };
    }
}
