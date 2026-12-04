using DevCraft.Cli.Menus;
using DevCraft.Cli.RepoGroups;
using DevCraft.Core.Domain;

namespace DevCraft.Cli.Projects;

/// <summary>
/// Where a project's agent flow runs: the launch folder when the CLI was launched in that project, otherwise a working
/// copy of the project that exists on disk (the operator picks when there are several).
/// </summary>
public static class ProjectCheckout
{
    public static string? Resolve(CliSession session, Project project)
    {
        if (session.Scope.ProjectId == project.Id)
        {
            return session.LaunchDirectory;
        }

        var repos = session.Call(ct => session.Client.GetReposAsync(ct));
        var groups = session.Call(ct => session.Client.GetRepoGroupsAsync(ct));
        if (!repos.IsSuccess || !groups.IsSuccess)
        {
            session.Report(!repos.IsSuccess ? repos : groups);
            return null;
        }

        List<string> paths = (repos.Value ?? [])
            .Where(r => r.ProjectId == project.Id && !r.Missing)
            .Select(r => (groups.Value ?? []).FirstOrDefault(g => g.Id == r.RepoGroupId) is { } g ? Path.Combine(g.Path, r.FolderName) : null)
            .OfType<string>()
            .Where(Directory.Exists)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        switch (paths.Count)
        {
            case 0:
                session.Console.WriteStatus($"No working copy of {project.Name} is on disk. Add a repository under Links and Repositories, or launch devcraft inside the checkout.");
                return null;
            case 1:
                return paths[0];
            default:
                string chosen = session.Console.Select($"Which checkout of {project.Name}?", [.. paths, ReposScreen.Back]);
                return chosen == ReposScreen.Back ? null : chosen;
        }
    }
}
