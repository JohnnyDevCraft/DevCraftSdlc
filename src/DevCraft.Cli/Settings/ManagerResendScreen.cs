using DevCraft.Cli.Menus;
using DevCraft.Core.Api;
using DevCraft.Core.Api.Contracts;

namespace DevCraft.Cli.Settings;

/// <summary>
/// Settings > DevCraft Manager > Resend records (WI-151 TASK-105, R11): records Manager is missing per its inventory, or every
/// record of a Project, marked to be sent again after one confirmation. Reading the inventory contacts Manager, so it runs
/// only when the operator picks it.
/// </summary>
public sealed class ManagerResendScreen(CliSession session)
{
    public const string MissingChoice = "Records Manager is missing";
    public const string ProjectChoice = "Every record of a Project";
    public const string Back = "Back";

    public void Run()
    {
        while (true)
        {
            switch (session.Console.Select("Resend records", [MissingChoice, ProjectChoice, Back]))
            {
                case MissingChoice:
                    ResendMissing();
                    break;
                case ProjectChoice:
                    ResendProject();
                    break;
                default:
                    return;
            }
        }
    }

    private void ResendMissing()
    {
        ApiResult<ManagerResendCandidatesView> loaded = session.Call(ct => session.Client.GetManagerResendCandidatesAsync(ct));
        if (!loaded.IsSuccess || loaded.Value is null)
        {
            session.Report(loaded);
            return;
        }

        ManagerResendCandidatesView view = loaded.Value;
        if (!view.Available)
        {
            session.Console.WriteStatus(view.Reason ?? "Manager's inventory is not available.");
            return;
        }

        if (view.Candidates.Count == 0)
        {
            session.Console.WriteStatus("Manager has every record this computer sent.");
            return;
        }

        foreach (ManagerSyncRecordRefView candidate in view.Candidates.Take(20))
        {
            session.Console.WriteStatus($"  {candidate.EntityType} {candidate.SourceId}");
        }

        Send($"Resend {view.Candidates.Count} records Manager is missing?", new ManagerResendApiRequest(Records: view.Candidates));
    }

    private void ResendProject()
    {
        ApiResult<ManagerCompletenessView> loaded = session.Call(ct => session.Client.GetManagerCompletenessAsync(ct));
        if (!loaded.IsSuccess || loaded.Value is null)
        {
            session.Report(loaded);
            return;
        }

        List<(string Name, Guid Id)> projects = [.. loaded.Value.Projects.Where(p => p.ProjectId is not null)
            .Select(p => (p.Name ?? p.ProjectId!.Value.ToString(), p.ProjectId!.Value))];
        List<string> labels = DistinctChoiceLabels.Make([.. projects.Select(p => (p.Name, p.Id.ToString()))], [Back]);
        int chosen = labels.IndexOf(session.Console.Select("Resend which Project?", [.. labels, Back]));
        if (chosen >= 0)
        {
            Send($"Resend every record of {labels[chosen]}?", new ManagerResendApiRequest(ProjectId: projects[chosen].Id));
        }
    }

    private void Send(string question, ManagerResendApiRequest request)
    {
        if (!session.Confirm(question))
        {
            session.Console.WriteStatus("Nothing was resent.");
            return;
        }

        ApiResult<ManagerActionCountResponse> result = session.Call(ct => session.Client.ResendManagerRecordsAsync(request, ct));
        session.Report(result, result.Value is { } done ? $"{done.Changed} records will be sent again in the next sync." : null);
    }
}
