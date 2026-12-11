using DevCraft.Cli.Menus;
using DevCraft.Core.Api;
using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Launching;

namespace DevCraft.Cli.Board;

/// <summary>
/// Open in VS Code / Open in Terminal from the CLI (WI-143 R5.1-R5.4). The service opens the app on its machine; the
/// CLI starts no process, so nothing opens inside the CLI's terminal, the menu returns at once, and a refusal is shown
/// as the service worded it. Copies and enabled flags come from <c>launch-targets</c>, the single source (A3).
/// </summary>
public sealed class FeatureLauncher(CliSession session)
{
    public const string Back = "Back";

    /// <summary>Opens one of the Feature's copies: one opens at once, several ask with the own copy first. Always false: nothing changed.</summary>
    public bool Launch(Guid featureId, string name, string target)
    {
        ApiResult<LaunchTargetsView> targets = session.Call(ct => session.Client.GetLaunchTargetsAsync(featureId, ct));
        if (!targets.IsSuccess || targets.Value is null)
        {
            session.Report(targets);
            return false;
        }

        List<LaunchCopy> copies = [.. targets.Value.Copies.OrderByDescending(c => c.Own)];
        Guid? repoId = copies.Count == 1 ? copies[0].RepoId : null;
        if (copies.Count > 1)
        {
            List<string> labels = [.. copies.Select(Label)];
            string choice = session.Console.Select($"Which working copy of {name}?", [.. labels, Back]);
            int index = labels.IndexOf(choice);
            if (index < 0)
            {
                return false;
            }

            repoId = copies[index].RepoId;
        }

        Send(new LaunchRequest(target, featureId, repoId));
        return false;
    }

    /// <summary>Opens one copy from Repo Group details, by repo id (WI-143 R2.5).</summary>
    public void LaunchRepo(Guid repoId, string target) => Send(new LaunchRequest(target, null, repoId));

    public static string Label(LaunchCopy copy) => copy.Own ? $"{copy.Project} (this Feature)  {copy.Path}" : $"{copy.Project}  {copy.Path}";

    private void Send(LaunchRequest request)
    {
        ApiResult<LaunchResponse> result = session.Call(ct => session.Client.LaunchAsync(request, ct));
        session.Report(result, result.Value?.Message ?? "Opened.");
    }
}
