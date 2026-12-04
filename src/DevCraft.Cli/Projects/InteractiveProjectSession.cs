using DevCraft.Cli.Agents;
using DevCraft.Cli.Menus;

namespace DevCraft.Cli.Projects;

/// <summary>
/// One interactive agent conversation about a project with the AN-10 hand-back: write the fields to a temp folder,
/// run the agent in the checkout, list the changed fields, ask which to keep, and save only those
/// (read-change-write on a fresh GET). The hand-back folder is always deleted.
/// </summary>
public sealed class InteractiveProjectSession(CliSession session, InteractiveAgentLauncher launcher)
{
    public void Run(AgentChoice choice, Guid projectId, string task, string workingDirectory)
    {
        var project = session.Call(ct => session.Client.GetProjectJsonAsync(projectId, ct));
        if (!project.IsSuccess || project.Value is null)
        {
            session.Report(project);
            return;
        }

        using ProjectHandback handback = new(project.Value);
        string name = project.Value["name"]?.GetValue<string>() ?? "";
        int exitCode = launcher.Launch(choice, ProjectPrompts.Interactive(task, name, handback.Folder), workingDirectory);
        if (exitCode == InteractiveAgentLauncher.NotStarted)
        {
            return;
        }

        if (exitCode != 0)
        {
            // Reported, but the hand-back is still offered: what the agent wrote before it stopped is the operator's call.
            session.Console.WriteStatus($"{choice.System.Name} exited with code {exitCode}.");
        }

        var changed = handback.Changed();
        if (changed.Count == 0)
        {
            session.Console.WriteStatus("The agent changed no project fields; nothing was saved.");
            return;
        }

        session.Console.WriteStatus($"The agent changed: {string.Join(", ", changed.Select(c => c.Field.Label))}.");
        var keep = session.Console.SelectMany($"Save which changes to {name}?", changed.Select(c => c.Field.Label).ToList());
        Dictionary<string, string?> values = changed.Where(c => keep.Contains(c.Field.Label)).ToDictionary(c => c.Field.Key, c => (string?)c.Text);
        if (values.Count == 0)
        {
            session.Console.WriteStatus("No change was confirmed; nothing was saved.");
            return;
        }

        ProjectFieldSaver.Save(session, projectId, values,
            $"Saved {string.Join(", ", changed.Where(c => values.ContainsKey(c.Field.Key)).Select(c => c.Field.Label))} to {name}.");
    }
}
