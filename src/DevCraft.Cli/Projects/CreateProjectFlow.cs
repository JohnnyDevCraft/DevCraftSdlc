using DevCraft.Cli.Agents;
using DevCraft.Cli.Menus;
using DevCraft.Cli.RepoGroups;
using DevCraft.Core.Configuration;
using DevCraft.Core.Domain;

namespace DevCraft.Cli.Projects;

/// <summary>
/// Create Project (Beta 12 TASK-055, R4.12): pick a project type from <c>GET /api/library/templates</c> (every
/// template is a project type, by convention), create the Project record through the API, then run the interactive
/// conversation in the target folder with the AN-10 hand-back filling the Project fields.
/// </summary>
public sealed class CreateProjectFlow(CliSession session, ProjectFlowsFactory flows)
{
    public const string Back = "Back";

    public void Run()
    {
        if (flows.Create(session.Console) is not { } tools)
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
        ]));
        string name = form.Values.GetValueOrDefault("name", "").Trim();
        if (!form.Saved || name.Length == 0)
        {
            session.Console.WriteStatus("A name is required; no project was created.");
            return;
        }

        string folder = session.Console.Ask("Folder to create the project in").Trim();
        if (folder.Length == 0)
        {
            session.Console.WriteStatus("A folder is required; no project was created.");
            return;
        }

        folder = Path.GetFullPath(folder.StartsWith('~') ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), folder.TrimStart('~', '/', '\\')) : folder);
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
        Directory.CreateDirectory(folder);
        var systems = session.Call(ct => session.Client.GetAgentSystemsAsync(ct));
        var settings = session.Call(ct => session.Client.GetSettingsAsync(ct));
        if (!systems.IsSuccess || !settings.IsSuccess)
        {
            session.Report(systems.IsSuccess ? settings : systems);
            return;
        }

        if (new AgentSelectionPrompt(session.Console).Choose(systems.Value ?? [], settings.Value ?? new AppConfig(), $"Which agent should create {name}?") is not { } choice)
        {
            return;
        }

        new InteractiveProjectSession(session, tools.Interactive).Run(choice, id, ProjectPrompts.CreateProject(name, template.Name, template.Content, folder), folder);
    }
}
