using DevCraft.Cli.Menus;

namespace DevCraft.Cli.Projects;

/// <summary>
/// The seven project documents: view or edit each in the text editor (Beta 12 TASK-050, R4.8). A save sends only the
/// edited field, read-change-write on the whole record.
/// </summary>
public sealed class ProjectDocumentsScreen(CliSession session)
{
    public const string View = "View";
    public const string Edit = "Edit";
    public const string Back = "Back";

    public void Run(Guid projectId)
    {
        while (true)
        {
            string choice = session.Console.Select("Project documents", [.. ProjectFields.Documents.Select(f => f.Label), Back]);
            if (ProjectFields.Documents.FirstOrDefault(f => f.Label == choice) is not { } field)
            {
                return;
            }

            string action = session.Console.Select(field.Label, [View, Edit, Back]);
            if (action == Back)
            {
                continue;
            }

            var project = session.Call(ct => session.Client.GetProjectJsonAsync(projectId, ct));
            if (!project.IsSuccess || project.Value is null)
            {
                session.Report(project);
                return;
            }

            string text = project.Value[field.Key]?.GetValue<string>() ?? "";
            if (action == View)
            {
                session.Console.WriteStatus(text.Trim().Length == 0 ? $"{field.Label} is empty." : text);
                continue;
            }

            TextEditResult edited = session.Console.EditText(new TextEditOptions($"{field.Label} of {project.Value["name"]?.GetValue<string>()}", text));
            if (edited.Saved)
            {
                ProjectFieldSaver.Save(session, projectId, new Dictionary<string, string?> { [field.Key] = edited.Text }, $"{field.Label} saved.");
            }
        }
    }
}
