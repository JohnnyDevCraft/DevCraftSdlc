using DevCraft.Cli.Menus;
using DevCraft.Cli.RepoGroups;
using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Domain;

namespace DevCraft.Cli.Projects;

/// <summary>
/// A project's standards, architectures and governance links, saved as one whole-list replace like the UI's Save, and
/// its repositories through the repos endpoints (Beta 12 TASK-051, R4.9).
/// </summary>
public sealed class ProjectLinksScreen(CliSession session)
{
    public const string Standards = "Standards";
    public const string Architectures = "Architectures";
    public const string Governance = "Governance";
    public const string Repositories = "Repositories";
    public const string Add = "Add";
    public const string Remove = "Remove";
    public const string AddRepository = "Add Repository";
    public const string MoveRepository = "Move a Repository Here";
    public const string RemoveRepository = "Remove Repository";
    public const string Back = "Back";

    public void Run(Project project)
    {
        while (true)
        {
            switch (session.Console.Select($"Links of {project.Name}", [Standards, Architectures, Governance, Repositories, Back]))
            {
                case Standards:
                    Library<Standard>(project, "standards", Standards, l => l.StandardIds, (l, ids) => l with { StandardIds = ids });
                    break;
                case Architectures:
                    Library<Architecture>(project, "architectures", Architectures, l => l.ArchitectureIds, (l, ids) => l with { ArchitectureIds = ids });
                    break;
                case Governance:
                    Library<Governance>(project, "governance", Governance, l => l.GovernanceIds, (l, ids) => l with { GovernanceIds = ids });
                    break;
                case Repositories:
                    Repos(project);
                    break;
                default:
                    return;
            }
        }
    }

    private void Library<T>(Project project, string kind, string label, Func<ProjectLinks, List<Guid>?> get, Func<ProjectLinks, List<Guid>, ProjectLinks> set)
        where T : LibraryItem
    {
        while (true)
        {
            var links = session.Call(ct => session.Client.GetProjectLinksAsync(project.Id, ct));
            var options = session.Call(ct => session.Client.GetLibraryOptionsAsync<T>(kind, ct));
            if (!links.IsSuccess || links.Value is null || !options.IsSuccess)
            {
                session.Report(!links.IsSuccess || links.Value is null ? links : options);
                return;
            }

            List<Guid> linked = get(links.Value) ?? [];
            var labels = ChoiceLabels.For(options.Value ?? [], i => i.Name, i => i.Id);
            string current = string.Join(", ", labels.Where(l => linked.Contains(l.Item.Id)).Select(l => l.Label));
            string action = session.Console.Select($"{label} linked to {project.Name}: {(current.Length == 0 ? "none" : current)}", [Add, Remove, Back]);
            List<Guid> next;
            switch (action)
            {
                case Add:
                    var addable = labels.Where(l => !linked.Contains(l.Item.Id)).ToList();
                    if (addable.Count == 0)
                    {
                        session.Console.WriteStatus($"Every {label.ToLowerInvariant()} item is already linked.");
                        continue;
                    }

                    var added = session.Console.SelectMany($"{label} to link", addable.Select(l => l.Label).ToList());
                    next = [.. linked, .. addable.Where(l => added.Contains(l.Label)).Select(l => l.Item.Id)];
                    break;
                case Remove:
                    var removable = labels.Where(l => linked.Contains(l.Item.Id)).ToList();
                    var removed = session.Console.SelectMany($"{label} to unlink", removable.Select(l => l.Label).ToList());
                    HashSet<Guid> gone = removable.Where(l => removed.Contains(l.Label)).Select(l => l.Item.Id).ToHashSet();
                    next = linked.Where(id => !gone.Contains(id)).ToList();
                    break;
                default:
                    return;
            }

            if (next.Count == linked.Count && next.All(linked.Contains))
            {
                session.Console.WriteStatus("Nothing changed; nothing was saved.");
                continue;
            }

            // Whole-list replace of all three lists, as the UI's Save sends them.
            ProjectLinks body = set(links.Value with
            {
                StandardIds = links.Value.StandardIds ?? [],
                ArchitectureIds = links.Value.ArchitectureIds ?? [],
                GovernanceIds = links.Value.GovernanceIds ?? [],
            }, next);
            session.Report(session.Call(ct => session.Client.SaveProjectLinksAsync(project.Id, body, ct)), $"{label} links saved.");
        }
    }

    private void Repos(Project project)
    {
        var repos = session.Call(ct => session.Client.GetReposAsync(ct));
        var groups = session.Call(ct => session.Client.GetRepoGroupsAsync(ct));
        if (!repos.IsSuccess || !groups.IsSuccess)
        {
            session.Report(!repos.IsSuccess ? repos : groups);
            return;
        }

        List<Repo> all = repos.Value ?? [];
        List<RepoGroup> groupList = groups.Value ?? [];
        List<Repo> own = all.Where(r => r.ProjectId == project.Id).ToList();
        string Path(Repo r) => groupList.FirstOrDefault(g => g.Id == r.RepoGroupId) is { } g ? System.IO.Path.Combine(g.Path, r.FolderName) : $"{r.FolderName} (no group)";
        string listed = own.Count == 0 ? "none" : string.Join(", ", own.Select(Path));
        switch (session.Console.Select($"Repositories of {project.Name}: {listed}", [AddRepository, MoveRepository, RemoveRepository, Back]))
        {
            case AddRepository:
                AddRepo(project, groupList);
                break;
            case MoveRepository:
                var others = ChoiceLabels.For(all.Where(r => r.ProjectId != project.Id), Path, r => r.Id);
                if (others.Count == 0)
                {
                    session.Console.WriteStatus("No repository of another project to move.");
                    return;
                }

                string moving = session.Console.Select("Repository to move to this project", [.. others.Select(o => o.Label), Back]);
                if (others.FirstOrDefault(o => o.Label == moving).Item is { } repo)
                {
                    Repo moved = new() { Id = repo.Id, FolderName = repo.FolderName, ProjectId = project.Id, RepoGroupId = repo.RepoGroupId };
                    session.Report(session.Call(ct => session.Client.UpdateRepoAsync(moved, ct)), $"{repo.FolderName} now belongs to {project.Name}.");
                }

                break;
            case RemoveRepository:
                var mine = ChoiceLabels.For(own, Path, r => r.Id);
                string removing = session.Console.Select("Repository to remove", [.. mine.Select(o => o.Label), Back]);
                if (mine.FirstOrDefault(o => o.Label == removing).Item is { } gone
                    && session.Confirm($"Remove repository {gone.FolderName} from DevCraft? The folder on disk is not deleted."))
                {
                    session.Report(session.Call(ct => session.Client.DeleteRepoAsync(gone.Id, ct)), $"Repository {gone.FolderName} removed.");
                }

                break;
        }
    }

    private void AddRepo(Project project, List<RepoGroup> groups)
    {
        FieldEditResult result = session.Console.EditFields(new FieldEditOptions($"Add Repository to {project.Name}",
            [new FieldEditField("folderName", "Folder name", "", Required: true)]));
        string folder = result.Values.GetValueOrDefault("folderName", "").Trim();
        if (!result.Saved || folder.Length == 0)
        {
            return;
        }

        var labels = ChoiceLabels.For(groups, g => g.Name, g => g.Id);
        string chosen = session.Console.Select("Repo Group (optional)", [ReposScreen.NoGroup, .. labels.Select(l => l.Label)]);
        Guid? groupId = labels.FirstOrDefault(l => l.Label == chosen).Item?.Id;
        Repo repo = new() { FolderName = folder, ProjectId = project.Id, RepoGroupId = groupId };
        session.Report(session.Call(ct => session.Client.CreateRepoAsync(repo, ct)), $"Repository {folder} added.");
    }
}
