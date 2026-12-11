using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using DevCraft.Core.Workflow;

namespace DevCraft.Core.Automation;

/// <summary>
/// Gives working copies to open Features that have none and are about to run, per Work Item, using the availability
/// rule of <see cref="RepoAvailability"/> (RG-6, RG-7, RG-8, RG-13, RG-14, RG-16). A Feature is about to run when the
/// operator pressed Run or its Work Item is automated (Full or Gated). Idle Features, such as Features imported from
/// Version 1, get no copy until then (AFC-10). Features of a Work Item already placed in a group stay in that group.
/// </summary>
public sealed class WorkingCopyAllocator(DevCraftDbContext db, IGitInspector git, string baseBranch = "")
{
    /// <summary>The working copy's folder: the group's path with a leading <c>~</c> expanded to the home folder.</summary>
    public static string PathOf(Repo repo) => Path.Combine(ExpandHome(repo.RepoGroup?.Path ?? ""), repo.FolderName);

    public static string ExpandHome(string path)
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (path == "~")
        {
            return home;
        }

        if (!path.StartsWith("~/", StringComparison.Ordinal) && !path.StartsWith("~\\", StringComparison.Ordinal))
        {
            return path;
        }

        // On Windows a typed "~/Source/repos" must become C:\Users\me\Source\repos, not a mix of separators.
        var rest = Path.DirectorySeparatorChar == '\\' ? path[2..].Replace('/', '\\') : path[2..];
        return Path.Combine(home, rest);
    }

    public void Allocate(TickReport report)
    {
        var waiting = db.Features
            .Where(f => f.RepoId == null && f.Status != FeatureStatus.Complete && f.Status != FeatureStatus.Canceled)
            .Where(f => f.RunRequested || (f.WorkItem.AutomationLevel != AutomationLevel.None && f.Status != FeatureStatus.Blocked))
            .Select(f => f.WorkItemId)
            .Distinct()
            .ToList();
        var availability = new RepoAvailability(db, git, baseBranch);
        foreach (var workItemId in waiting)
        {
            AllocateWorkItem(workItemId, availability, report);
        }
    }

    private void AllocateWorkItem(Guid workItemId, RepoAvailability availability, TickReport report)
    {
        var features = db.Features.Where(f => f.WorkItemId == workItemId).ToList()
            .Where(f => FeatureLifecycle.IsOpen(f.Status)).ToList();
        var automated = db.WorkItems.Where(w => w.Id == workItemId).Select(w => w.AutomationLevel).Single() != AutomationLevel.None;
        // A Blocked Feature without a copy waits for the operator: it gets one only when Run is pressed (D6), so a Feature
        // released by Reset Repository is not handed a copy and resumed by the Blocked agent on its own.
        var unassigned = features.Where(f => f.RepoId == null && (f.RunRequested || (automated && f.Status != FeatureStatus.Blocked))).ToList();
        var written = unassigned.Select(f => f.ProjectId).Distinct().ToList();
        var read = db.WorkItemProjects.Where(p => p.WorkItemId == workItemId && !p.Writes).Select(p => p.ProjectId).ToList()
            .Except(written).ToList();
        var placedGroup = features.Where(f => f.RepoId != null)
            .Select(f => db.Repos.Where(r => r.Id == f.RepoId).Select(r => r.RepoGroupId).FirstOrDefault())
            .FirstOrDefault(id => id != null);

        var choice = availability.FindGroup(written, placedGroup is null ? read : [], report, workItemId, placedGroup);
        if (choice is null)
        {
            report.WaitingForCopy.AddRange(unassigned.Select(f => f.Id));
            return;
        }

        if (availability.IsLockedNow(choice.Group.Id))
        {
            RepoAvailability.WaitForLockedGroup(report, workItemId, choice);
            report.WaitingForCopy.AddRange(unassigned.Select(f => f.Id));
            return;
        }

        foreach (var feature in unassigned)
        {
            feature.RepoId = choice.Repos[feature.ProjectId].Id;
        }

        db.SaveChanges();
    }
}
