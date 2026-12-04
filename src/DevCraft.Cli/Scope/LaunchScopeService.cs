using DevCraft.Cli.RepoGroups;
using DevCraft.Core.Api;
using DevCraft.Core.Scope;

namespace DevCraft.Cli.Scope;

/// <summary>
/// Works out the launch scope once per session: the repository root from git, matched against the service's tracked
/// checkouts. Not a repository, or no match, is global scope; several projects are never guessed (Beta 12 TASK-009).
/// </summary>
public sealed class LaunchScopeService(IGitRunner git, IDevCraftApiClient client, IConsoleInteraction console)
{
    public const string GlobalChoice = "Global (all projects)";

    public ApiResult<LaunchScope> Resolve(string directory, CancellationToken cancellationToken = default)
    {
        TerminalProcessResult top;
        try
        {
            top = git.Run(directory, ["rev-parse", "--show-toplevel"]);
        }
        catch (InvalidOperationException exception)
        {
            console.WriteStatus($"{exception.Message} Using global scope.");
            return Ok(LaunchScope.Global);
        }

        string root = top.StandardOutput.Trim();
        if (top.ExitCode != 0 || root.Length == 0)
        {
            return Ok(LaunchScope.Global);
        }

        var groups = client.GetRepoGroupsAsync(cancellationToken).GetAwaiter().GetResult();
        if (!groups.IsSuccess)
        {
            return groups.As<LaunchScope>(null);
        }

        var repos = client.GetReposAsync(cancellationToken).GetAwaiter().GetResult();
        if (!repos.IsSuccess)
        {
            return repos.As<LaunchScope>(null);
        }

        var projects = client.GetProjectsAsync(cancellationToken).GetAwaiter().GetResult();
        if (!projects.IsSuccess)
        {
            return projects.As<LaunchScope>(null);
        }

        ScopeResolution resolution = ScopeResolver.Resolve(root, groups.Value ?? [], repos.Value ?? [], projects.Value ?? []);
        return resolution.Kind switch
        {
            ScopeKind.One => Ok(new LaunchScope(resolution.Project!.ProjectId, resolution.Project.ProjectName)),
            ScopeKind.Many => Ok(Choose(root, resolution.Candidates)),
            _ => Ok(LaunchScope.Global),
        };
    }

    private LaunchScope Choose(string root, IReadOnlyList<ScopeCandidate> candidates)
    {
        // Names repeat, and a project may even be called "Global (all projects)", so map the chosen label, never the name.
        List<(string Label, ScopeCandidate Item)> labels = ChoiceLabels.For(candidates, c => c.ProjectName, c => c.ProjectId)
            .Select(l => l.Label == GlobalChoice ? (Label: $"{l.Label} ({l.Item.ProjectId.ToString()[..8]})", l.Item) : l)
            .OrderBy(l => l.Label, StringComparer.OrdinalIgnoreCase)
            .ToList();
        string answer = console.Select($"Several projects track {root}. Which scope should this session use?", [.. labels.Select(l => l.Label), GlobalChoice]);
        ScopeCandidate? chosen = answer == GlobalChoice ? null : labels.FirstOrDefault(l => l.Label == answer).Item;
        return chosen is null ? LaunchScope.Global : new LaunchScope(chosen.ProjectId, chosen.ProjectName);
    }

    private static ApiResult<LaunchScope> Ok(LaunchScope scope) => new(ApiResultKind.Ok, null, scope);
}
