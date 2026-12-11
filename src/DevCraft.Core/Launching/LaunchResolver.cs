using DevCraft.Core.Automation;
using DevCraft.Core.Configuration;
using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Core.Launching;

/// <summary>
/// Turns a launch request into a folder and a program (WI-143 TASK-021, TASK-022). The folder comes only from stored
/// records (a Feature's assigned copy, a held sibling copy of its Work Item in the same group, or a Repo), must be
/// rooted and exist. It reads and never writes: no allocation, branch change, release or agent start (R2.5). The
/// launch-targets read and the launch share it, so they cannot disagree.
/// </summary>
public sealed class LaunchResolver(
    DevCraftDbContext db,
    IReadOnlyList<EditorInstall> editors,
    AppConfig config,
    TerminalPlatform platform,
    IReadOnlyList<(TerminalEntry Entry, bool Available)> terminals,
    Func<string, bool> directoryExists)
{
    public const string NoCopy = "This Feature has no working copy assigned yet; DevCraft assigns one when the Feature runs.";

    public static string FolderMissing(string path) => $"The working copy folder {path} does not exist. Rescan the Repo Group, then try again.";

    public LaunchTargetsView? Targets(Guid featureId)
    {
        var copies = CopiesOf(featureId);
        if (copies is null)
        {
            return null;
        }

        var own = copies.FirstOrDefault(c => c.Own);
        return new LaunchTargetsView(featureId, copies, Availability(LaunchTarget.VsCode, own), Availability(LaunchTarget.Terminal, own));
    }

    public LaunchPlan Resolve(string? target, Guid? featureId, Guid? repoId)
    {
        if (target is not (LaunchTarget.VsCode or LaunchTarget.Terminal))
        {
            return LaunchPlan.BadRequest("Choose target vscode or terminal.");
        }

        LaunchCopy? copy;
        if (featureId is Guid id)
        {
            var copies = CopiesOf(id);
            if (copies is null)
            {
                return new LaunchPlan(null, "Feature not found.", NotFound: true);
            }

            copy = repoId is Guid chosen ? copies.FirstOrDefault(c => c.RepoId == chosen) : copies.FirstOrDefault(c => c.Own);
            if (copy is null)
            {
                return repoId is null
                    ? LaunchPlan.Refuse(NoCopy)
                    : LaunchPlan.BadRequest("That working copy is not held by this Feature's Work Item in its Repo Group; choose one of the copies listed for the Feature.");
            }
        }
        else if (repoId is Guid onlyRepo)
        {
            var repo = db.Repos.AsNoTracking().Include(r => r.RepoGroup).Include(r => r.Project).FirstOrDefault(r => r.Id == onlyRepo);
            if (repo is null)
            {
                return new LaunchPlan(null, "Repo not found.", NotFound: true);
            }

            var path = WorkingCopyAllocator.PathOf(repo);
            copy = new LaunchCopy(repo.Id, repo.Project.Name, path, true, Rooted(path) && directoryExists(path));
        }
        else
        {
            return LaunchPlan.BadRequest("Give a featureId or a repoId.");
        }

        if (!Rooted(copy.Path) || !copy.Exists)
        {
            return LaunchPlan.Refuse(FolderMissing(copy.Path));
        }

        return target == LaunchTarget.VsCode ? VsCode(copy) : Terminal(copy);
    }

    private LaunchPlan VsCode(LaunchCopy copy)
    {
        var (install, error) = EditorChoice.Resolve(editors, config.Editor.VsCode);
        return install is null
            ? LaunchPlan.Refuse(error!)
            : new LaunchPlan(FolderLaunch.VsCode(platform, install, copy.Path), $"Opened {copy.Path} in {install.Name}.");
    }

    private LaunchPlan Terminal(LaunchCopy copy)
    {
        var (entry, error) = ChosenTerminal();
        if (entry is null)
        {
            return LaunchPlan.Refuse(error!);
        }

        var launch = entry.FolderLauncher?.Invoke(copy.Path);
        return launch is null ? LaunchPlan.Refuse(entry.FolderReason!) : new LaunchPlan(launch, $"Opened {copy.Path} in a new {entry.Name} window.");
    }

    /// <summary>
    /// Open in Terminal reuses the agent terminal choice (C4). With none chosen it takes the platform default when that
    /// can open a folder, else the first installed terminal that can: on Debian and Ubuntu the default is
    /// x-terminal-emulator, which has no folder flag (PR #16 review S5). The agent-terminal default is unchanged.
    /// </summary>
    private (TerminalEntry? Entry, string? Error) ChosenTerminal()
    {
        var chosen = string.IsNullOrWhiteSpace(config.Terminal.Default) ? DefaultFolderTerminal() : config.Terminal.Default.Trim();
        var found = terminals.FirstOrDefault(t => string.Equals(t.Entry.Id, chosen, StringComparison.OrdinalIgnoreCase));
        if (found.Entry is null || !found.Available)
        {
            return (null, chosen is null
                ? "No supported terminal was found on this computer; install one and choose it in Settings."
                : $"Terminal '{chosen}' is not detected on this computer; choose another terminal in Settings.");
        }

        return (found.Entry, null);
    }

    private string? DefaultFolderTerminal()
    {
        var platformDefault = TerminalCatalog.PlatformDefault(platform, terminals);
        var entry = terminals.FirstOrDefault(t => string.Equals(t.Entry.Id, platformDefault, StringComparison.OrdinalIgnoreCase));
        return entry.Entry?.FolderLauncher is not null
            ? platformDefault
            : terminals.FirstOrDefault(t => t.Available && t.Entry.FolderLauncher is not null).Entry?.Id ?? platformDefault;
    }

    private LaunchAvailability Availability(string target, LaunchCopy? own)
    {
        string? app;
        string? reason;
        if (target == LaunchTarget.VsCode)
        {
            var (install, error) = EditorChoice.Resolve(editors, config.Editor.VsCode);
            (app, reason) = (install?.Name, error);
        }
        else
        {
            var (entry, error) = ChosenTerminal();
            (app, reason) = (entry?.Name, error ?? entry?.FolderReason);
        }

        reason ??= own is null ? NoCopy : !Rooted(own.Path) || !own.Exists ? FolderMissing(own.Path) : null;
        return new LaunchAvailability(reason is null, app, reason);
    }

    /// <summary>
    /// The Feature's own copy, then the copies other Features of its Work Item hold in the same group, ordered by Project;
    /// null when the Feature does not exist. Never the group root. A Complete or Canceled Feature no longer holds its copy,
    /// the same rule as <see cref="Automation.RepoAvailability.Holders"/>, so a copy since given to another Work Item is
    /// never offered (PR #16 review S6, R2.2).
    /// </summary>
    private List<LaunchCopy>? CopiesOf(Guid featureId)
    {
        var feature = db.Features.AsNoTracking().Include(f => f.Repo).ThenInclude(r => r!.RepoGroup).Include(f => f.Repo).ThenInclude(r => r!.Project)
            .FirstOrDefault(f => f.Id == featureId);
        if (feature is null)
        {
            return null;
        }

        var copies = new List<LaunchCopy>();
        if (feature.Repo is not { } own)
        {
            return copies;
        }

        copies.Add(Copy(own, true));
        var siblings = db.Features.AsNoTracking().Include(f => f.Repo).ThenInclude(r => r!.RepoGroup).Include(f => f.Repo).ThenInclude(r => r!.Project)
            .Where(f => f.WorkItemId == feature.WorkItemId && f.Id != feature.Id && f.Repo != null && f.Repo.RepoGroupId == own.RepoGroupId
                        && f.Status != FeatureStatus.Complete && f.Status != FeatureStatus.Canceled)
            .ToList()
            .Select(f => f.Repo!)
            .Where(r => r.Id != own.Id)
            .DistinctBy(r => r.Id)
            .OrderBy(r => r.Project.Name, StringComparer.OrdinalIgnoreCase);
        copies.AddRange(siblings.Select(r => Copy(r, false)));
        return copies;
    }

    private LaunchCopy Copy(Repo repo, bool own)
    {
        var path = WorkingCopyAllocator.PathOf(repo);
        return new LaunchCopy(repo.Id, repo.Project.Name, path, own, Rooted(path) && directoryExists(path));
    }

    private static bool Rooted(string path) => Path.IsPathRooted(path);
}
