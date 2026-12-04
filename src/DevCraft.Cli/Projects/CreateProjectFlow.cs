using DevCraft.Cli.Agents;
using DevCraft.Cli.Menus;
using DevCraft.Cli.RepoGroups;
using DevCraft.Core.Domain;

namespace DevCraft.Cli.Projects;

/// <summary>
/// Create Project (Beta 12 TASK-055, R4.12): pick a project type from <c>GET /api/library/templates</c> (every
/// template is a project type, by convention), create the Project record through the API, then run the interactive
/// conversation in the target folder with the AN-10 hand-back filling the Project fields. The folder is part of
/// the form and is created before the record, so a bad path leaves no project behind.
/// </summary>
public sealed class CreateProjectFlow(CliSession session, ProjectFlowsFactory flows)
{
    public const string Back = "Back";

    public void Run()
    {
        if (!flows.Available)
        {
            session.Console.WriteStatus("Agent flows are not available in this session.");
            return;
        }

        var templates = session.Call(ct => session.Client.GetLibraryOptionsAsync<ProjectTemplate>("templates", ct));
        if (!templates.IsSuccess)
        {
            session.Report(templates);
            return;
        }

        var labels = ChoiceLabels.For(templates.Value ?? [], t => t.Name, t => t.Id);
        if (labels.Count == 0)
        {
            session.Console.WriteStatus("There are no project types in the library. Add one under Library > Project Types and try again.");
            return;
        }

        string chosen = session.Console.Select("Select a project type", [.. labels.Select(l => l.Label), Back]);
        if (labels.FirstOrDefault(l => l.Label == chosen).Item is not { } template)
        {
            return;
        }

        FieldEditResult form = session.Console.EditFields(new FieldEditOptions($"New {template.Name} project",
        [
            new FieldEditField("name", "Name", "", Required: true),
            new FieldEditField("remoteRepoUrl", "Remote URL", ""),
            new FieldEditField("description", "Description", ""),
            new FieldEditField("folder", "Folder to create the project in", "", Required: true),
        ]));
        if (!form.Saved)
        {
            session.Console.WriteStatus("Cancelled; no project was created.");
            return;
        }

        string name = form.Values.GetValueOrDefault("name", "").Trim();
        string folder = form.Values.GetValueOrDefault("folder", "").Trim();
        if (name.Length == 0 || folder.Length == 0)
        {
            session.Console.WriteStatus("A name and a folder are required; no project was created.");
            return;
        }

        // The folder is checked and created before the record, so a bad path leaves no project behind.
        if (CreateFolder(folder) is not { } target)
        {
            return;
        }

        if (AgentLaunchSetup.Load(session) is not { } setup
            || setup.Choose(session.Console, $"Which agent should create {name}?") is not { } choice)
        {
            return;
        }

        Project record = new()
        {
            Name = name,
            RemoteRepoUrl = form.Values.GetValueOrDefault("remoteRepoUrl", "").Trim(),
            Description = form.Values.GetValueOrDefault("description", "").Trim(),
        };
        var created = session.Call(ct => session.Client.CreateProjectAsync(record, ct));
        session.Report(created, $"Project {name} created.");
        if (!created.IsSuccess)
        {
            return;
        }

        Guid id = created.Value?.Id is { } returned && returned != Guid.Empty ? returned : record.Id;
        ProjectAgentTools tools = flows.Create(session.Console, setup.Settings);
        new InteractiveProjectSession(session, tools.Interactive).Run(choice, id, ProjectPrompts.CreateProject(name, template.Name, template.Content, target), target);
    }

    private string? CreateFolder(string folder)
    {
        try
        {
            string path = Path.GetFullPath(folder.StartsWith('~')
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), folder.TrimStart('~', '/', '\\'))
                : folder);
            return Directory.CreateDirectory(path).FullName;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            session.Console.WriteStatus($"Could not create the folder {folder}: {exception.Message} No project was created.");
            return null;
        }
    }
}
