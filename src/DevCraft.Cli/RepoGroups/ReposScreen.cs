using DevCraft.Cli.Assist;
using DevCraft.Cli.Menus;
using DevCraft.Cli.Navigation;
using DevCraft.Core.Automation;
using DevCraft.Core.Domain;

namespace DevCraft.Cli.RepoGroups;

/// <summary>
/// Repositories: list, add, edit and remove (folder name, project, optional group) (Beta 12 TASK-042, R4.2). The legacy
/// "Remove Working Copy" maps to removing the repository record; the folder on disk is never deleted (C2).
/// </summary>
public sealed class ReposScreen(CliSession session)
{
    public const string Title = "Repositories";
    public const string Edit = "Edit";
    public const string RemoveWorkingCopy = "Remove Working Copy";
    public const string Back = "Back";
    public const string NoGroup = "(none)";

    public void Run()
    {
        while (true)
        {
            var repos = session.Call(ct => session.Client.GetReposAsync(ct));
            var projects = session.Call(ct => session.Client.GetProjectsAsync(ct));
            var groups = session.Call(ct => session.Client.GetRepoGroupsAsync(ct));
            if (!repos.IsSuccess || !projects.IsSuccess || !groups.IsSuccess)
            {
                session.Report(!repos.IsSuccess ? repos : !projects.IsSuccess ? projects : groups);
                return;
            }

            List<Repo> list = repos.Value ?? [];
            List<Project> projectList = projects.Value ?? [];
            List<RepoGroup> groupList = groups.Value ?? [];
            NavigationResult choice = session.Console.NavigateList(new NavigationListOptions(
                Title,
                list.Select(r => new NavigationItem(r.Id.ToString(), Label(r, projectList, groupList))).ToList(),
                ["Each repository is a working copy folder of a project. n adds one."]));
            switch (choice.Intent)
            {
                case NavigationIntent.Back:
                    return;
                case NavigationIntent.New:
                    if (Form("Add Repository", new Repo(), projectList, groupList) is { } added)
                    {
                        session.Report(session.Call(ct => session.Client.CreateRepoAsync(added, ct)), $"Repository {added.FolderName} added.");
                    }

                    break;
                case NavigationIntent.Open when list.FirstOrDefault(r => r.Id.ToString() == choice.ItemId) is { } repo:
                    Actions(repo, projectList, groupList);
                    break;
            }
        }
    }

    private static string Label(Repo repo, List<Project> projects, List<RepoGroup> groups)
    {
        string project = projects.FirstOrDefault(p => p.Id == repo.ProjectId)?.Name ?? "(unknown project)";
        string group = groups.FirstOrDefault(g => g.Id == repo.RepoGroupId)?.Name ?? NoGroup;
        return $"{repo.FolderName}  {project}  group: {group}{(repo.Missing ? "  [missing]" : "")}";
    }

    private void Actions(Repo repo, List<Project> projects, List<RepoGroup> groups)
    {
        switch (session.Console.Select(repo.FolderName, [Edit, RemoveWorkingCopy, AssistAction.Label, Back]))
        {
            case Edit:
                if (Form($"Edit Repository {repo.FolderName}", repo, projects, groups) is { } edited)
                {
                    session.Report(session.Call(ct => session.Client.UpdateRepoAsync(edited, ct)), $"Repository {edited.FolderName} saved.");
                }

                break;
            case RemoveWorkingCopy:
                if (session.Confirm($"Remove repository {repo.FolderName} from DevCraft? The folder on disk is not deleted."))
                {
                    session.Report(session.Call(ct => session.Client.DeleteRepoAsync(repo.Id, ct)), $"Repository {repo.FolderName} removed.");
                }

                break;
            case AssistAction.Label:
                new AssistAction(session).Run(AssistTargetType.Repo, repo.Id);
                break;
        }
    }

    /// <summary>Folder name in a form, then the project and the optional group, each offering the current value first.</summary>
    private Repo? Form(string title, Repo current, List<Project> projects, List<RepoGroup> groups)
    {
        if (projects.Count == 0)
        {
            session.Console.WriteStatus("Create a project first; every repository belongs to one.");
            return null;
        }

        FieldEditResult result = session.Console.EditFields(new FieldEditOptions(title,
            [new FieldEditField("folderName", "Folder name", current.FolderName, Required: true)]));
        if (!result.Saved)
        {
            return null;
        }

        string folder = result.Values.GetValueOrDefault("folderName", "").Trim();
        if (folder.Length == 0)
        {
            session.Console.WriteStatus("A folder name is required; nothing was saved.");
            return null;
        }

        var projectLabels = ChoiceLabels.CurrentFirst(ChoiceLabels.For(projects, p => p.Name, p => p.Id), p => p.Id == current.ProjectId);
        string projectLabel = session.Console.Select("Project", projectLabels.Select(l => l.Label).ToList());
        Project project = projectLabels.First(l => l.Label == projectLabel).Item;

        var groupLabels = ChoiceLabels.CurrentFirst(ChoiceLabels.For(groups, g => g.Name, g => g.Id), g => g.Id == current.RepoGroupId);
        List<string> groupChoices = groupLabels.Select(l => l.Label).ToList();
        if (current.RepoGroupId is null)
        {
            groupChoices.Insert(0, NoGroup);
        }
        else
        {
            groupChoices.Add(NoGroup);
        }

        string groupLabel = session.Console.Select("Repo Group (optional)", groupChoices);
        Guid? groupId = groupLabel == NoGroup ? null : groupLabels.First(l => l.Label == groupLabel).Item.Id;

        return new Repo { Id = current.Id, FolderName = folder, ProjectId = project.Id, RepoGroupId = groupId };
    }
}
