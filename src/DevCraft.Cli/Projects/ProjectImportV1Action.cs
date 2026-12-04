using DevCraft.Cli.Menus;
using DevCraft.Core.Api.Contracts;

namespace DevCraft.Cli.Projects;

/// <summary>Imports DevCraft 1.x projects and shows the nine counters, notes and errors the UI shows (Beta 12 TASK-052, R4.10).</summary>
public sealed class ProjectImportV1Action(CliSession session)
{
    public void Run()
    {
        var result = session.Console.RunStatus("Importing Version 1 projects (waiting for the DevCraft service)...",
            () => session.Call(ct => session.Client.ImportProjectsV1Async(ct)));
        if (!result.IsSuccess || result.Value is null)
        {
            session.Report(result);
            return;
        }

        foreach (string line in Lines(result.Value))
        {
            session.Console.WriteStatus(line);
        }
    }

    public static IEnumerable<string> Lines(ProjectImportResult r)
    {
        if (r.ProfileFolder is { Length: > 0 } folder)
        {
            yield return $"Imported from {folder}";
        }

        yield return $"Projects added: {r.ProjectsAdded}";
        yield return $"Repo Groups added: {r.GroupsAdded}";
        yield return $"Repositories added: {r.ReposAdded}";
        yield return $"Features added: {r.FeaturesAdded}";
        yield return $"Features skipped: {r.FeaturesSkipped}";
        yield return $"Work Items added: {r.WorkItemsAdded}";
        yield return $"Documents added: {r.DocumentsAdded}";
        yield return $"Attachments added: {r.AttachmentsAdded}";
        yield return $"Binary files skipped: {r.BinaryFilesSkipped}";
        foreach (string note in r.Notes ?? [])
        {
            yield return $"Note: {note}";
        }

        foreach (string error in r.Errors ?? [])
        {
            yield return $"Error: {error}";
        }
    }
}
