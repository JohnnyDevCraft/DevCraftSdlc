using System.Text.Json.Nodes;
using DevCraft.Cli.Assist;
using DevCraft.Cli.Menus;
using DevCraft.Cli.Navigation;
using DevCraft.Core.Automation;
using DevCraft.Core.Domain;

namespace DevCraft.Cli.Projects;

/// <summary>
/// Projects: list, details, create, edit and delete (name, remote URL, description), the documents, links, AI Assist
/// and the adapted agent flows (Beta 12 TASK-049 to TASK-054, R4.7 to R4.11). In project scope there is no list: the
/// screen opens straight into the scoped project's details.
/// </summary>
public sealed class ProjectsMenu(CliSession session, ProjectFlowsFactory flows)
{
    public const string Title = "Projects";
    public const string Edit = "Edit";
    public const string Documents = "Documents";
    public const string Links = "Links and Repositories";
    public const string AutoMerge = "Automatic Merge";
    public const string Delete = "Delete";
    public const string Back = "Back";

    public void Run()
    {
        if (session.Scope.ProjectId is { } scoped)
        {
            Open(scoped);
            return;
        }

        while (true)
        {
            var projects = session.Call(ct => session.Client.GetProjectsAsync(ct));
            if (!projects.IsSuccess)
            {
                session.Report(projects);
                return;
            }

            List<Project> list = projects.Value ?? [];
            NavigationResult choice = session.Console.NavigateList(new NavigationListOptions(
                Title,
                list.Select(p => new NavigationItem(p.Id.ToString(), $"{p.Name}  {p.RemoteRepoUrl}")).ToList(),
                ["n creates a project record. Create Project (from a project type) is on the Projects menu."]));
            switch (choice.Intent)
            {
                case NavigationIntent.Back:
                    return;
                case NavigationIntent.New:
                    Create();
                    break;
                case NavigationIntent.Open when list.FirstOrDefault(p => p.Id.ToString() == choice.ItemId) is { } project:
                    Details(project.Id);
                    break;
            }
        }
    }

    /// <summary>Opens one project's details until the operator goes back (for other screens, through <see cref="CliScreens"/>).</summary>
    public void Open(Guid id)
    {
        while (Details(id))
        {
        }
    }

    private void Create()
    {
        if (Form("New Project", new Project()) is not { } values)
        {
            return;
        }

        Project project = new() { Name = values["name"]!, RemoteRepoUrl = values["remoteRepoUrl"] ?? "", Description = values["description"] };
        session.Report(session.Call(ct => session.Client.CreateProjectAsync(project, ct)), $"Project {project.Name} created.");
    }

    /// <summary>Shows the project and runs one action; false when the operator goes back or deletes it.</summary>
    private bool Details(Guid id)
    {
        var loaded = session.Call(ct => session.Client.GetProjectAsync(id, ct));
        if (!loaded.IsSuccess || loaded.Value is null)
        {
            session.Report(loaded);
            return false;
        }

        Project project = loaded.Value;
        foreach (string line in Lines(project))
        {
            session.Console.WriteStatus(line);
        }

        ProjectAgentFlows agentFlows = new(session, flows);
        List<string> actions = [Edit, Documents, Links, AutoMerge, .. ProjectAgentFlows.Actions, AssistAction.Label, Delete, Back];
        string choice = session.Console.Select(project.Name, actions);
        switch (choice)
        {
            case Edit:
                if (Form($"Edit Project {project.Name}", project) is { } values)
                {
                    ProjectFieldSaver.Save(session, id, values, $"Project {values["name"]} saved.");
                }

                return true;
            case Documents:
                new ProjectDocumentsScreen(session).Run(id);
                return true;
            case Links:
                new ProjectLinksScreen(session).Run(project);
                return true;
            case AutoMerge:
                EditAutoMerge(project);
                return true;
            case AssistAction.Label:
                new AssistAction(session).Run(AssistTargetType.Project, id);
                return true;
            case Delete:
                if (session.Confirm($"Delete project {project.Name}?"))
                {
                    var deleted = session.Call(ct => session.Client.DeleteProjectAsync(id, ct));
                    session.Report(deleted, $"Project {project.Name} deleted.");
                    return !deleted.IsSuccess;
                }

                return true;
            case Back:
                return false;
            default:
                agentFlows.Run(choice, project);
                return true;
        }
    }

    /// <summary>The Project's automatic merge switch (WI-145 R1), saved by its own call.</summary>
    private void EditAutoMerge(Project project)
    {
        FieldEditResult result = session.Console.EditFields(new FieldEditOptions($"Automatic Merge - {project.Name}",
            [new FieldEditField("enabled", "Merge finished Features automatically (yes or no; the master switch in Settings must be on too)", project.AutoMerge ? "yes" : "no")]));
        if (!result.Saved)
        {
            session.Console.WriteStatus("Automatic merge was not changed.");
            return;
        }

        bool? enabled = result.Values.GetValueOrDefault("enabled", "").Trim().ToLowerInvariant() switch
        {
            "yes" or "y" or "true" => true,
            "no" or "n" or "false" => false,
            _ => null,
        };
        if (enabled is not { } on || on == project.AutoMerge)
        {
            session.Console.WriteStatus(enabled is null ? "Enter yes or no; nothing was saved." : "Automatic merge was not changed.");
            return;
        }

        session.Report(session.Call(ct => session.Client.SetProjectAutoMergeAsync(project.Id, on, ct)), $"Automatic merge for {project.Name} is {(on ? "on" : "off")}.");
    }

    private static IEnumerable<string> Lines(Project project)
    {
        yield return $"Project: {project.Name}";
        yield return $"Remote URL: {(project.RemoteRepoUrl.Length == 0 ? "(none)" : project.RemoteRepoUrl)}";
        yield return $"Description: {(string.IsNullOrWhiteSpace(project.Description) ? "(none)" : project.Description)}";
        yield return $"Automatic merge: {(project.AutoMerge ? "on" : "off")}";
        JsonObject json = new()
        {
            ["architecture"] = project.Architecture, ["discovery"] = project.Discovery, ["theme"] = project.Theme, ["design"] = project.Design,
            ["standards"] = project.Standards, ["model"] = project.Model, ["governance"] = project.Governance,
        };
        foreach (ProjectField field in ProjectFields.Documents)
        {
            string text = json[field.Key]?.GetValue<string>() ?? "";
            yield return $"{field.Label}: {(text.Trim().Length == 0 ? "(empty)" : $"{text.Split('\n').Length} lines")}";
        }
    }

    /// <summary>Name, remote URL and description, pre-filled; null when cancelled or the name is empty.</summary>
    private Dictionary<string, string?>? Form(string title, Project current)
    {
        FieldEditResult result = session.Console.EditFields(new FieldEditOptions(title,
        [
            new FieldEditField("name", "Name", current.Name, Required: true),
            new FieldEditField("remoteRepoUrl", "Remote URL", current.RemoteRepoUrl),
            new FieldEditField("description", "Description", current.Description ?? ""),
        ]));
        if (!result.Saved)
        {
            return null;
        }

        string name = result.Values.GetValueOrDefault("name", "").Trim();
        if (name.Length == 0)
        {
            session.Console.WriteStatus("A name is required; nothing was saved.");
            return null;
        }

        return new Dictionary<string, string?>
        {
            ["name"] = name,
            ["remoteRepoUrl"] = result.Values.GetValueOrDefault("remoteRepoUrl", "").Trim(),
            ["description"] = result.Values.GetValueOrDefault("description", "").Trim(),
        };
    }
}
